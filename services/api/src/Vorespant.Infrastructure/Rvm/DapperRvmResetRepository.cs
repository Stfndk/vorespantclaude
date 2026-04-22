using System.Data;
using Dapper;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// Dapper-backed adapter for <see cref="IRvmResetRepository"/>. Hosts the
/// GAP-003 atomic quota reserve — the single most critical SQL statement in
/// the RVM module.
/// </summary>
/// <remarks>
/// <para>
/// The quota table (<c>rvm.ResetQuota</c>) carries one row per
/// <c>(RvmSerial, DayLocal)</c>. The reserve is a MERGE that either inserts
/// the first row for today (counter = 1) or conditionally updates an existing
/// row with <c>WHERE counter &lt; @cap</c>. Because both branches happen in
/// the same statement, concurrent callers cannot both squeeze past the cap —
/// SQL Server takes an update lock on the matched row and serialises them.
/// </para>
/// <para>
/// The MERGE's <c>OUTPUT</c> clause returns the post-update counter when the
/// reserve succeeded. When zero rows are affected (cap already reached) the
/// OUTPUT yields nothing and the method returns <c>null</c>.
/// </para>
/// </remarks>
public sealed class DapperRvmResetRepository : IRvmResetRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperRvmResetRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<int?> TryReserveQuotaAsync(
        string rvmSerial,
        DateOnly quotaDayLocal,
        int dailyCap,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rvmSerial);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (dailyCap <= 0) throw new ArgumentOutOfRangeException(nameof(dailyCap), "Daily cap must be >= 1");

        // Single-statement atomic reserve. Returns the new counter value when
        // the reserve succeeds, and zero rows (i.e. null) when the cap is hit.
        //
        // Why MERGE over INSERT...ON CONFLICT: SQL Server does not have native
        // "ON CONFLICT DO UPDATE" semantics; the equivalent is MERGE with a
        // HOLDLOCK table hint to prevent the well-known MERGE upsert race.
        const string sql = @"
DECLARE @out TABLE (NewCounter int);

MERGE rvm.ResetQuota WITH (HOLDLOCK) AS target
USING (SELECT @RvmSerial AS RvmSerial, @DayLocal AS DayLocal) AS source
    ON target.RvmSerial = source.RvmSerial
   AND target.DayLocal  = source.DayLocal
WHEN MATCHED AND target.Counter < @DailyCap THEN
    UPDATE SET Counter = target.Counter + 1
WHEN NOT MATCHED BY TARGET THEN
    INSERT (RvmSerial, DayLocal, Counter)
    VALUES (@RvmSerial, @DayLocal, 1)
OUTPUT inserted.Counter INTO @out;

SELECT TOP 1 NewCounter FROM @out;";

        var cmd = new CommandDefinition(sql, new
        {
            RvmSerial = rvmSerial,
            DayLocal = quotaDayLocal.ToDateTime(TimeOnly.MinValue),
            DailyCap = dailyCap,
        }, transaction, cancellationToken: ct);

        var newCounter = await connection.ExecuteScalarAsync<int?>(cmd).ConfigureAwait(false);
        return newCounter;
    }

    /// <inheritdoc />
    public async Task<int> GetUsedResetsAsync(string rvmSerial, DateOnly quotaDayLocal, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var used = await conn.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT Counter FROM rvm.ResetQuota WHERE RvmSerial = @rvmSerial AND DayLocal = @dayLocal",
            new { rvmSerial, dayLocal = quotaDayLocal.ToDateTime(TimeOnly.MinValue) },
            cancellationToken: ct)).ConfigureAwait(false);
        return used ?? 0;
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(
        RvmReset reset,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(reset);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
INSERT INTO rvm.ResetAttempt
    (Id, StoreId, RvmSerial, TriggeringAlarmId, ActorUserId, ActorRole,
     RequestedAt, Outcome, CompletedAt, FailureReason)
OUTPUT inserted.Id
VALUES
    (COALESCE(NULLIF(@Id, '00000000-0000-0000-0000-000000000000'), NEWID()),
     @StoreId, @RvmSerial, @TriggeringAlarmId, @ActorUserId, @ActorRole,
     @RequestedAt, @Outcome, @CompletedAt, @FailureReason);";

        var cmd = new CommandDefinition(sql, new
        {
            reset.Id,
            reset.StoreId,
            reset.RvmSerial,
            reset.TriggeringAlarmId,
            reset.ActorUserId,
            reset.ActorRole,
            reset.RequestedAt,
            Outcome = reset.Outcome.ToString(),
            reset.CompletedAt,
            reset.FailureReason,
        }, transaction, cancellationToken: ct);

        return await connection.ExecuteScalarAsync<Guid>(cmd).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> StampOutcomeAsync(
        Guid resetId,
        RvmResetOutcome outcome,
        DateTimeOffset completedAtUtc,
        string? failureReason,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
UPDATE rvm.ResetAttempt
   SET Outcome       = @Outcome,
       CompletedAt   = @CompletedAt,
       FailureReason = @FailureReason
 WHERE Id = @Id;";

        var cmd = new CommandDefinition(sql, new
        {
            Id = resetId,
            Outcome = outcome.ToString(),
            CompletedAt = completedAtUtc,
            FailureReason = failureReason,
        }, transaction, cancellationToken: ct);

        var rows = await connection.ExecuteAsync(cmd).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RvmReset>> ListRecentForStoreAsync(
        Guid storeId,
        int windowDays,
        CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var since = DateTimeOffset.UtcNow.AddDays(-windowDays);
        var rows = await conn.QueryAsync<ResetRow>(
            new CommandDefinition(
                "SELECT Id, StoreId, RvmSerial, TriggeringAlarmId, ActorUserId, ActorRole, " +
                "RequestedAt, Outcome, CompletedAt, FailureReason " +
                "FROM rvm.ResetAttempt " +
                "WHERE StoreId = @storeId AND RequestedAt >= @since " +
                "ORDER BY RequestedAt DESC",
                new { storeId, since },
                cancellationToken: ct)).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    private static RvmReset Map(ResetRow row) => new(
        Id: row.Id,
        StoreId: row.StoreId,
        RvmSerial: row.RvmSerial,
        TriggeringAlarmId: row.TriggeringAlarmId,
        ActorUserId: row.ActorUserId,
        ActorRole: row.ActorRole,
        RequestedAt: row.RequestedAt,
        Outcome: Enum.TryParse<RvmResetOutcome>(row.Outcome, ignoreCase: true, out var o)
            ? o : RvmResetOutcome.Queued,
        CompletedAt: row.CompletedAt,
        FailureReason: row.FailureReason);

    private sealed class ResetRow
    {
        public Guid Id { get; set; }
        public Guid StoreId { get; set; }
        public string RvmSerial { get; set; } = string.Empty;
        public Guid? TriggeringAlarmId { get; set; }
        public Guid ActorUserId { get; set; }
        public string ActorRole { get; set; } = string.Empty;
        public DateTimeOffset RequestedAt { get; set; }
        public string Outcome { get; set; } = string.Empty;
        public DateTimeOffset? CompletedAt { get; set; }
        public string? FailureReason { get; set; }
    }
}
