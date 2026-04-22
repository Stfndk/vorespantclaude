using System.Data;
using Dapper;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// Dapper-backed adapter for <see cref="IRvmAlarmRepository"/>. Targets the
/// <c>rvm.RvmAlarm</c> table created by the V0005 migration (added alongside
/// this task).
/// </summary>
/// <remarks>
/// The alarm table carries a composite natural key
/// <c>(RvmSerial, AlarmCode, OccurredAt)</c> to keep the Tomra DIS re-delivery
/// scenario idempotent — see <see cref="UpsertAsync"/>. Reads are driven by
/// indexed lookups on <c>StoreId</c> and <c>RvmSerial</c>.
/// </remarks>
public sealed class DapperRvmAlarmRepository : IRvmAlarmRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperRvmAlarmRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<RvmAlarm?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<AlarmRow>(
            new CommandDefinition(
                "SELECT Id, StoreId, RvmSerial, AlarmCode, Severity, OccurredAt, ClearedAt, Description " +
                "FROM rvm.RvmAlarm WHERE Id = @id",
                new { id }, cancellationToken: ct)).ConfigureAwait(false);
        return row is null ? null : Map(row);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RvmAlarm>> ListActiveForStoreAsync(Guid storeId, int take, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<AlarmRow>(
            new CommandDefinition(
                "SELECT TOP (@take) Id, StoreId, RvmSerial, AlarmCode, Severity, OccurredAt, ClearedAt, Description " +
                "FROM rvm.RvmAlarm WHERE StoreId = @storeId AND ClearedAt IS NULL " +
                "ORDER BY OccurredAt DESC",
                new { storeId, take }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RvmAlarm>> ListActiveForRvmAsync(string rvmSerial, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<AlarmRow>(
            new CommandDefinition(
                "SELECT Id, StoreId, RvmSerial, AlarmCode, Severity, OccurredAt, ClearedAt, Description " +
                "FROM rvm.RvmAlarm WHERE RvmSerial = @rvmSerial AND ClearedAt IS NULL " +
                "ORDER BY OccurredAt DESC",
                new { rvmSerial }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<Guid> UpsertAsync(
        RvmAlarm alarm,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(alarm);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        // MERGE by composite natural key. Returns the persistent id regardless of
        // whether the row was inserted or matched.
        const string sql = @"
DECLARE @out TABLE (Id uniqueidentifier);

MERGE rvm.RvmAlarm AS target
USING (SELECT @RvmSerial AS RvmSerial, @AlarmCode AS AlarmCode, @OccurredAt AS OccurredAt) AS source
    ON target.RvmSerial = source.RvmSerial
   AND target.AlarmCode = source.AlarmCode
   AND target.OccurredAt = source.OccurredAt
WHEN MATCHED THEN
    UPDATE SET ClearedAt = @ClearedAt,
               Description = @Description,
               Severity = @Severity
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Id, StoreId, RvmSerial, AlarmCode, Severity, OccurredAt, ClearedAt, Description)
    VALUES (COALESCE(NULLIF(@Id, '00000000-0000-0000-0000-000000000000'), NEWID()),
            @StoreId, @RvmSerial, @AlarmCode, @Severity, @OccurredAt, @ClearedAt, @Description)
OUTPUT inserted.Id INTO @out;

SELECT TOP 1 Id FROM @out;";

        var cmd = new CommandDefinition(sql, new
        {
            alarm.Id,
            alarm.StoreId,
            alarm.RvmSerial,
            alarm.AlarmCode,
            Severity = alarm.Severity.ToString(),
            alarm.OccurredAt,
            alarm.ClearedAt,
            alarm.Description,
        }, transaction, cancellationToken: ct);

        var id = await connection.ExecuteScalarAsync<Guid>(cmd).ConfigureAwait(false);
        return id;
    }

    private static RvmAlarm Map(AlarmRow row) => new(
        Id: row.Id,
        StoreId: row.StoreId,
        RvmSerial: row.RvmSerial,
        AlarmCode: row.AlarmCode,
        Severity: Enum.TryParse<RvmAlarmSeverity>(row.Severity, ignoreCase: true, out var sev)
            ? sev : RvmAlarmSeverity.Unknown,
        OccurredAt: row.OccurredAt,
        ClearedAt: row.ClearedAt,
        Description: row.Description);

    private sealed class AlarmRow
    {
        public Guid Id { get; set; }
        public Guid StoreId { get; set; }
        public string RvmSerial { get; set; } = string.Empty;
        public string AlarmCode { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public DateTimeOffset OccurredAt { get; set; }
        public DateTimeOffset? ClearedAt { get; set; }
        public string? Description { get; set; }
    }
}
