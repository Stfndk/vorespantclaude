using System.Data;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Common;
using Vorespant.Data;

namespace Vorespant.Messaging;

/// <summary>
/// Publisher surface consumed by application code.
/// </summary>
/// <remarks>
/// <para>
/// The canonical publish path is <see cref="EnqueueAsync{T}"/> — it writes an
/// <c>OutboxMessages</c> row inside the caller's ambient SQL transaction. The
/// <see cref="OutboxDispatcher"/> picks the row up on its next tick and ships it
/// to Service Bus. This is the only way to guarantee that a domain-event
/// publish is atomic with the SQL write that produced it — without the outbox
/// we would lose events on any crash between COMMIT and SendMessageAsync.
/// </para>
/// <para>
/// <see cref="PublishAsync{T}"/> is exposed as a direct fire-and-forget path for
/// the rare case where no DB write is involved (e.g. a bootstrapping ping).
/// Application code should prefer <see cref="EnqueueAsync{T}"/> in every
/// request handler.
/// </para>
/// </remarks>
public interface IMessagePublisher
{
    /// <summary>
    /// Enqueue a domain event onto the outbox inside the caller's open
    /// transaction. The dispatcher publishes the row asynchronously.
    /// </summary>
    /// <typeparam name="T">Payload type — serialised with the web-default JSON contract.</typeparam>
    /// <param name="topic">Target Service Bus topic (e.g. <c>visit-events</c>).</param>
    /// <param name="message">The payload to wrap in a <see cref="MessageEnvelope"/>.</param>
    /// <param name="connection">
    /// Open SQL connection. Must be the same connection currently enlisted in
    /// <paramref name="transaction"/>.
    /// </param>
    /// <param name="transaction">
    /// The transaction that will COMMIT the row alongside the rest of the
    /// application write. Required — direct enqueue outside a transaction
    /// defeats the atomicity guarantee.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    Task EnqueueAsync<T>(
        string topic,
        T message,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default) where T : class;

    /// <summary>
    /// Publish a message directly, bypassing the outbox. Use only when the
    /// event is not atomic with any DB write.
    /// </summary>
    Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class;
}

/// <summary>
/// Azure Service Bus-backed publisher. Single <see cref="ServiceBusClient"/> is
/// shared across the process; per-topic <see cref="ServiceBusSender"/> instances
/// are created lazily and cached — creating a fresh sender per publish
/// exhausts AMQP links under load.
/// </summary>
/// <remarks>
/// Authenticates via <see cref="DefaultAzureCredential"/> when a namespace FQDN
/// is configured; falls back to connection-string auth for local dev only. The
/// Azure SDK handles token refresh + reconnection under the hood.
/// </remarks>
public sealed class ServiceBusPublisher : IMessagePublisher, IAsyncDisposable
{
    private readonly ServiceBusClient _client;
    private readonly VorespantMessagingOptions _options;
    private readonly ICorrelationAccessor _correlation;
    private readonly IClock _clock;
    private readonly ILogger<ServiceBusPublisher> _log;

    // Senders are cheap but not free; cache per-topic for the process lifetime.
    // ConcurrentDictionary on a string key is safe for read-heavy workloads.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ServiceBusSender> _senders = new();

    public ServiceBusPublisher(
        IConfiguration configuration,
        IOptions<VorespantMessagingOptions> options,
        ICorrelationAccessor correlation,
        IClock clock,
        ILogger<ServiceBusPublisher> log)
        : this(
            configuration,
            options,
            correlation,
            clock,
            log,
            BuildClient(configuration, options.Value))
    {
    }

    /// <summary>
    /// Test-seam constructor — allows integration tests to inject a pre-built
    /// <see cref="ServiceBusClient"/> (e.g. pointing at emulator / fake).
    /// </summary>
    public ServiceBusPublisher(
        IConfiguration configuration,
        IOptions<VorespantMessagingOptions> options,
        ICorrelationAccessor correlation,
        IClock clock,
        ILogger<ServiceBusPublisher> log,
        ServiceBusClient client)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(correlation);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(client);

        _options = options.Value;
        _correlation = correlation;
        _clock = clock;
        _log = log;
        _client = client;
    }

    /// <inheritdoc />
    public async Task EnqueueAsync<T>(
        string topic,
        T message,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        var envelope = BuildEnvelope(message);
        var body = JsonSerializer.Serialize(envelope, MessageEnvelope.SerializerOptions);

        // Outbox row id is a CLUSTERED bigint identity; MessageId on the
        // envelope is the duplicate-detection key. The dispatcher re-publishes
        // the same MessageId on retry, so Service Bus collapses duplicates.
        const string sql = """
            INSERT INTO dbo.OutboxMessages
                (Topic, MessageId, Body, OccurredAt, EventType, CorrelationId, PublishedAt, FailedAttempts)
            VALUES
                (@Topic, @MessageId, @Body, @OccurredAt, @EventType, @CorrelationId, NULL, 0);
        """;

        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                Topic = topic,
                envelope.MessageId,
                Body = body,
                envelope.OccurredAt,
                envelope.EventType,
                envelope.CorrelationId,
            },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);

        _log.LogDebug(
            "Outbox row enqueued — topic={Topic} messageId={MessageId} type={EventType} correlationId={CorrelationId}",
            topic, envelope.MessageId, envelope.EventType, envelope.CorrelationId);
    }

    /// <inheritdoc />
    public async Task PublishAsync<T>(string topic, T message, CancellationToken ct = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentNullException.ThrowIfNull(message);

        var envelope = BuildEnvelope(message);
        var body = JsonSerializer.Serialize(envelope, MessageEnvelope.SerializerOptions);

        var sender = _senders.GetOrAdd(topic, t => _client.CreateSender(t));
        var sbMessage = BuildServiceBusMessage(envelope, body);

        await sender.SendMessageAsync(sbMessage, ct).ConfigureAwait(false);

        _log.LogDebug(
            "Direct publish — topic={Topic} messageId={MessageId} type={EventType}",
            topic, envelope.MessageId, envelope.EventType);
    }

    /// <summary>
    /// Build a raw <see cref="ServiceBusMessage"/> from a pre-serialised envelope.
    /// Exposed internally so the dispatcher can re-ship an outbox row without
    /// re-serialising the payload.
    /// </summary>
    internal static ServiceBusMessage BuildServiceBusMessage(MessageEnvelope envelope, string body)
    {
        return new ServiceBusMessage(BinaryData.FromString(body))
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            ContentType = "application/json",
            Subject = envelope.EventType,
            ApplicationProperties =
            {
                ["producer"] = envelope.Producer,
                ["occurredAt"] = envelope.OccurredAt.ToString("O"),
            },
        };
    }

    /// <summary>
    /// Sender lookup used by the dispatcher. Cached per-topic; never disposed
    /// on individual publishes — senders are released by <see cref="DisposeAsync"/>.
    /// </summary>
    internal ServiceBusSender GetSender(string topic) =>
        _senders.GetOrAdd(topic, t => _client.CreateSender(t));

    private MessageEnvelope BuildEnvelope<T>(T message) where T : class
    {
        var payload = JsonSerializer.SerializeToElement(message, MessageEnvelope.SerializerOptions);
        return new MessageEnvelope(
            MessageId: Guid.NewGuid().ToString("N"),
            EventType: typeof(T).Name,
            OccurredAt: _clock.UtcNow,
            CorrelationId: _correlation.Current.CorrelationId,
            Producer: _options.ServiceName,
            Payload: payload);
    }

    private static ServiceBusClient BuildClient(IConfiguration configuration, VorespantMessagingOptions options)
    {
        var connectionString = configuration[options.ConnectionStringKey];
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return new ServiceBusClient(connectionString);
        }

        var fqdn = configuration[options.FullyQualifiedNamespaceKey]
            ?? throw new InvalidOperationException(
                $"Service Bus not configured. Expected either '{options.ConnectionStringKey}' (local dev) or '{options.FullyQualifiedNamespaceKey}' (Azure MI).");

        TokenCredential credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            ExcludeInteractiveBrowserCredential = true,
            ExcludeVisualStudioCodeCredential = true,
            ExcludeVisualStudioCredential = true,
        });

        return new ServiceBusClient(fqdn, credential);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var sender in _senders.Values)
        {
            await sender.DisposeAsync().ConfigureAwait(false);
        }
        _senders.Clear();
        await _client.DisposeAsync().ConfigureAwait(false);
    }
}
