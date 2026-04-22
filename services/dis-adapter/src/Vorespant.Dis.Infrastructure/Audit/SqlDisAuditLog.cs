using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data;
using Vorespant.Dis.Application.Audit;

namespace Vorespant.Dis.Infrastructure.Audit;

/// <summary>
/// Persists <see cref="DisAuditEntry"/> rows to <c>vp.DisAuditLog</c> in the Vores Pant SQL
/// database. Best-effort — failures are logged and swallowed so an outage of the audit table
/// never surfaces as a 5xx to the adapter caller.
/// </summary>
/// <remarks>
/// <para>
/// The table schema is owned by migration <c>V0006__dis_audit_log.sql</c> (applied by the
/// DbUp runner in <c>db/migrations/</c>). Keeping the writer here — rather than in
/// <c>Vorespant.Data</c> — means the API service does not take a direct dependency on the
/// DIS audit table.
/// </para>
/// </remarks>
public sealed class SqlDisAuditLog : IDisAuditLog
{
    private const string InsertSql = """
        INSERT INTO vp.DisAuditLog
            (CorrelationId, Upstream, Operation, StatusCode, DurationMs, PayloadHash, ErrorType, OccurredAt)
        VALUES
            (@CorrelationId, @Upstream, @Operation, @StatusCode, @DurationMs, @PayloadHash, @ErrorType, @OccurredAt);
        """;

    private readonly ISqlConnectionFactory _connections;
    private readonly ILogger<SqlDisAuditLog> _logger;

    /// <summary>
    /// Creates a SQL-backed audit log writer.
    /// </summary>
    /// <param name="connections">Connection factory — the writer opens one connection per call.</param>
    /// <param name="logger">Used to record audit-write failures at warn level (never throws).</param>
    public SqlDisAuditLog(ISqlConnectionFactory connections, ILogger<SqlDisAuditLog> logger)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(logger);
        _connections = connections;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task RecordAsync(DisAuditEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        try
        {
            await using var conn = (System.Data.Common.DbConnection)await _connections.CreateAsync(ct).ConfigureAwait(false);
            await conn.ExecuteAsync(new CommandDefinition(
                InsertSql,
                new
                {
                    entry.CorrelationId,
                    entry.Upstream,
                    entry.Operation,
                    entry.StatusCode,
                    DurationMs = (long)entry.Duration.TotalMilliseconds,
                    entry.PayloadHash,
                    entry.ErrorType,
                    entry.OccurredAt,
                },
                cancellationToken: ct,
                commandType: CommandType.Text)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Audit failure must NEVER fail the underlying DIS call — log and move on.
            _logger.LogWarning(
                ex,
                "Failed to write DIS audit row (correlation={CorrelationId} upstream={Upstream} op={Operation})",
                entry.CorrelationId,
                entry.Upstream,
                entry.Operation);
        }
    }
}
