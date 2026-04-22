using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data;

namespace Vorespant.Notifications.Worker.Inbox;

/// <summary>
/// SQL Server adapter for <see cref="IInboxWriter"/>. Writes to <c>vp.Notification</c> via a
/// <c>MERGE</c> keyed on <c>(UserId, SourceTopic, SourceMessageId)</c>. The source message
/// identity is the Service Bus message's <c>MessageId</c> — deterministic and stable across
/// retries — so replays are no-ops.
/// </summary>
public sealed class DapperInboxWriter : IInboxWriter
{
    private const string MergeSql = @"
MERGE vp.Notification AS target
USING (SELECT @Id AS Id, @UserId AS UserId, @Category AS Category, @Severity AS Severity,
              @Title AS Title, @Body AS Body, @StoreId AS StoreId,
              @SourceTopic AS SourceTopic, @SourceMessageId AS SourceMessageId,
              @ActionUrl AS ActionUrl, @CreatedAtUtc AS CreatedAtUtc) AS src
ON (target.UserId = src.UserId
    AND target.SourceTopic = src.SourceTopic
    AND target.SourceMessageId = src.SourceMessageId)
WHEN NOT MATCHED THEN
  INSERT (Id, UserId, Category, Severity, Title, Body, StoreId,
          SourceTopic, SourceMessageId, ActionUrl, CreatedAtUtc, ReadAtUtc)
  VALUES (src.Id, src.UserId, src.Category, src.Severity, src.Title, src.Body, src.StoreId,
          src.SourceTopic, src.SourceMessageId, src.ActionUrl, src.CreatedAtUtc, NULL)
OUTPUT $action;";

    private readonly ISqlConnectionFactory _sqlFactory;
    private readonly ILogger<DapperInboxWriter> _logger;

    /// <summary>
    /// Creates a new writer bound to the supplied SQL connection factory.
    /// </summary>
    public DapperInboxWriter(ISqlConnectionFactory sqlFactory, ILogger<DapperInboxWriter> logger)
    {
        _sqlFactory = sqlFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> UpsertAsync(InboxRow row, CancellationToken ct)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        var action = await conn.ExecuteScalarAsync<string?>(
            new CommandDefinition(MergeSql, ToParameters(row), cancellationToken: ct)).ConfigureAwait(false);
        return string.Equals(action, "INSERT", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task<int> UpsertManyAsync(IReadOnlyList<InboxRow> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return 0;

        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        using var tx = conn.BeginTransaction(IsolationLevel.ReadCommitted);
        var inserted = 0;
        try
        {
            foreach (var row in rows)
            {
                var action = await conn.ExecuteScalarAsync<string?>(
                    new CommandDefinition(MergeSql, ToParameters(row), tx, cancellationToken: ct)).ConfigureAwait(false);
                if (string.Equals(action, "INSERT", StringComparison.OrdinalIgnoreCase))
                    inserted++;
            }
            tx.Commit();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Inbox batch upsert failed — rolling back {Count} rows", rows.Count);
            tx.Rollback();
            throw;
        }
        return inserted;
    }

    private static object ToParameters(InboxRow row) => new
    {
        row.Id,
        row.UserId,
        Category = (int)row.Category,
        Severity = (int)row.Severity,
        row.Title,
        row.Body,
        row.StoreId,
        row.SourceTopic,
        row.SourceMessageId,
        row.ActionUrl,
        row.CreatedAtUtc,
    };
}
