using System.Data;
using Azure.Messaging.ServiceBus;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Cache;
using Vorespant.Common;
using Vorespant.Data;

namespace Vorespant.Messaging;

/// <summary>
/// Background service that drains <c>dbo.OutboxMessages</c> and ships rows to
/// Service Bus. Guarantees at-least-once delivery for events that were written
/// atomically with a SQL transaction via <see cref="IMessagePublisher.EnqueueAsync"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Single-writer leasing.</b> Every service replica runs this hosted service,
/// but only one replica at a time holds the <c>outbox-dispatcher:{service}</c>
/// lease in Redis. Losing the lease (or failing to renew) stops publishing
/// immediately so we don't get duplicate ships from two replicas racing.
/// Service Bus duplicate detection would catch most duplicates — the lease is
/// a belt-and-braces guard and a load optimisation.
/// </para>
/// <para>
/// <b>Failure semantics.</b> Transient Service Bus failures leave the row with
/// a bumped FailedAttempts; the next tick retries. Non-transient failures (e.g.
/// topic does not exist) are logged at Error and the row sits until an operator
/// investigates. The <see cref="VorespantMessagingOptions.OutboxBatchSize"/>
/// cap prevents a single tick from monopolising the sender during recovery.
/// </para>
/// </remarks>
public sealed class OutboxDispatcher : BackgroundService
{
    private readonly ISqlConnectionFactory _sqlFactory;
    private readonly IMessagePublisher _publisher;
    private readonly ICacheService _cache;
    private readonly VorespantMessagingOptions _options;
    private readonly ILogger<OutboxDispatcher> _log;

    private readonly string _leaseKey;
    private readonly string _leaseValue = Guid.NewGuid().ToString("N");

    public OutboxDispatcher(
        ISqlConnectionFactory sqlFactory,
        IMessagePublisher publisher,
        ICacheService cache,
        IOptions<VorespantMessagingOptions> options,
        ILogger<OutboxDispatcher> log)
    {
        _sqlFactory = sqlFactory;
        _publisher = publisher;
        _cache = cache;
        _options = options.Value;
        _log = log;
        // Namespace the lease by service so two services running in the same
        // Redis don't contend for each other's outbox.
        _leaseKey = _cache.BuildKey($"outbox-dispatcher:{_options.ServiceName}");
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation(
            "OutboxDispatcher starting. Poll={PollSeconds}s Batch={Batch} LeaseKey={LeaseKey}",
            _options.OutboxPollInterval.TotalSeconds, _options.OutboxBatchSize, _leaseKey);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await TryAcquireLeaseAsync(stoppingToken).ConfigureAwait(false))
                {
                    await DispatchOnceAsync(stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown — fall through to break.
                break;
            }
            catch (Exception ex)
            {
                // Top-level catch so a single tick failure doesn't tear down
                // the hosted service. Next tick will retry.
                _log.LogError(ex, "Outbox dispatcher tick failed");
            }

            try
            {
                await Task.Delay(_options.OutboxPollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _log.LogInformation("OutboxDispatcher stopped.");
    }

    /// <summary>
    /// Try to take (or refresh) the single-writer lease. Returns
    /// <see langword="true"/> if this replica is currently the dispatcher.
    /// </summary>
    /// <remarks>
    /// Uses <see cref="ICacheService.SetIfNotExistsAsync"/> — a SET NX PX.
    /// When Redis is down the cache service returns <see langword="true"/> by
    /// design; we treat that as "all replicas may publish" which, combined
    /// with Service Bus duplicate-detection, is safe. A brief Redis outage
    /// prefers event delivery over strict single-writer semantics.
    /// </remarks>
    private async Task<bool> TryAcquireLeaseAsync(CancellationToken ct)
    {
        return await _cache.SetIfNotExistsAsync(
            _leaseKey,
            _leaseValue,
            _options.LeaseDuration,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Run a single publish batch. Extracted so tests can drive it directly.
    /// </summary>
    internal async Task DispatchOnceAsync(CancellationToken ct)
    {
        // Short-lived connection per tick so we don't keep an idle SQL
        // connection open between polls.
        using var connection = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);

        const string selectSql = """
            SELECT TOP (@Batch)
                   Id, Topic, MessageId, Body, OccurredAt, EventType, CorrelationId, FailedAttempts
            FROM   dbo.OutboxMessages WITH (READPAST, UPDLOCK, ROWLOCK)
            WHERE  PublishedAt IS NULL
            ORDER  BY Id ASC;
        """;

        var rows = (await connection.QueryAsync<OutboxRow>(new CommandDefinition(
            selectSql,
            parameters: new { Batch = _options.OutboxBatchSize },
            cancellationToken: ct)).ConfigureAwait(false)).ToList();

        if (rows.Count == 0)
        {
            return;
        }

        _log.LogDebug("Outbox dispatcher fetched {Count} rows", rows.Count);

        foreach (var row in rows)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                await PublishRowAsync(connection, row, ct).ConfigureAwait(false);
            }
            catch (ServiceBusException ex) when (ex.IsTransient)
            {
                // Row stays pending. We bump FailedAttempts so operators can
                // spot a stuck row with a high counter.
                await MarkFailedAttemptAsync(connection, row.Id, ex.Message, ct).ConfigureAwait(false);
                _log.LogWarning(ex,
                    "Transient Service Bus failure publishing outbox row {Id} to {Topic} — will retry",
                    row.Id, row.Topic);
            }
            catch (Exception ex)
            {
                await MarkFailedAttemptAsync(connection, row.Id, ex.Message, ct).ConfigureAwait(false);
                _log.LogError(ex,
                    "Non-transient failure publishing outbox row {Id} to {Topic} — requires operator attention",
                    row.Id, row.Topic);
            }
        }
    }

    private async Task PublishRowAsync(IDbConnection connection, OutboxRow row, CancellationToken ct)
    {
        var sender = ((ServiceBusPublisher)_publisher).GetSender(row.Topic);

        // The envelope is already serialised on the row — no re-envelope here.
        // MessageId stays stable across retries so Service Bus dedups.
        var envelope = new MessageEnvelope(
            MessageId: row.MessageId,
            EventType: row.EventType,
            OccurredAt: row.OccurredAt,
            CorrelationId: row.CorrelationId,
            Producer: _options.ServiceName,
            Payload: default);

        var sbMessage = ServiceBusPublisher.BuildServiceBusMessage(envelope, row.Body);
        await sender.SendMessageAsync(sbMessage, ct).ConfigureAwait(false);

        const string markPublishedSql = """
            UPDATE dbo.OutboxMessages
               SET PublishedAt = SYSUTCDATETIME()
             WHERE Id = @Id
               AND PublishedAt IS NULL;
        """;
        await connection.ExecuteAsync(new CommandDefinition(
            markPublishedSql,
            new { row.Id },
            cancellationToken: ct)).ConfigureAwait(false);

        _log.LogDebug(
            "Outbox row {Id} published to {Topic} (messageId={MessageId})",
            row.Id, row.Topic, row.MessageId);
    }

    private static async Task MarkFailedAttemptAsync(IDbConnection connection, long id, string reason, CancellationToken ct)
    {
        const string sql = """
            UPDATE dbo.OutboxMessages
               SET FailedAttempts = FailedAttempts + 1,
                   LastFailureReason = @Reason,
                   LastFailedAt = SYSUTCDATETIME()
             WHERE Id = @Id;
        """;
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { Id = id, Reason = reason.Length > 1000 ? reason[..1000] : reason },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <summary>
    /// Shape of a row pulled from <c>dbo.OutboxMessages</c>. Kept internal so
    /// the outbox schema stays an implementation detail of this library.
    /// </summary>
    internal sealed record OutboxRow(
        long Id,
        string Topic,
        string MessageId,
        string Body,
        DateTimeOffset OccurredAt,
        string EventType,
        string CorrelationId,
        int FailedAttempts);
}
