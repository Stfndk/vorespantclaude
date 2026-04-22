using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data.Entities;
using Vorespant.Data.Extensions;

namespace Vorespant.Data.Repositories;

/// <summary>
/// Read/write access to the <c>vp.Visit</c> table (the Visit aggregate root
/// belongs logically to the Store — created by the scheduler and consumed by
/// drivers, stores, and KPI queries).
/// </summary>
public sealed class VisitRepository : IRepository<Visit>
{
    private readonly ISqlConnectionFactory _connections;
    private readonly ILogger<VisitRepository> _logger;

    public VisitRepository(ISqlConnectionFactory connections, ILogger<VisitRepository> logger)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private const string SelectColumns =
        "Id, ClusterKey, StoreId, ScheduledFor, StartedAt, CompletedAt, Status, " +
        "DriverUserId, CollectedBagsCount, Notes, ApprovalStatus, RequestedByUserId, " +
        "AutoApprovedAt, CreatedAt, UpdatedAt, DeletedAt, RowVersion";

    /// <inheritdoc />
    public async Task<Visit?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Visit
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QuerySingleOrDefaultAsync<Visit>(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns upcoming (scheduled or in-flight) visits for a store within the
    /// next <paramref name="windowDays"/> days, ordered by scheduled time.
    /// Uses the composite index <c>IX_Visit_Store_ScheduledFor</c>.
    /// </summary>
    public async Task<IReadOnlyList<Visit>> GetUpcomingForStoreAsync(
        Guid storeId, int windowDays = 30, CancellationToken ct = default)
    {
        if (windowDays is < 1 or > 365)
        {
            throw new ArgumentOutOfRangeException(nameof(windowDays), windowDays, "windowDays must be between 1 and 365.");
        }

        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Visit
            WHERE StoreId = @StoreId
              AND DeletedAt IS NULL
              AND Status IN ('scheduled', 'en-route', 'on-site')
              AND ScheduledFor >= SYSUTCDATETIME()
              AND ScheduledFor <  DATEADD(DAY, @WindowDays, SYSUTCDATETIME())
            ORDER BY ScheduledFor ASC;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QueryAsync<Visit>(sql, new { StoreId = storeId, WindowDays = windowDays }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Counts live (non-deleted, non-cancelled) visits for a store on the
    /// given UTC calendar day. Used by the capacity check on CreateVisit
    /// (GAP-002). Window is inclusive on the lower bound, exclusive on the
    /// upper — matches the Europe/Copenhagen business day once the caller
    /// has normalised the offset.
    /// </summary>
    public async Task<int> CountForStoreOnDayAsync(
        Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default)
    {
        const string sql = @"
            SELECT COUNT(1)
            FROM vp.Visit
            WHERE StoreId = @StoreId
              AND DeletedAt IS NULL
              AND Status <> 'cancelled'
              AND ScheduledFor >= @DayStart
              AND ScheduledFor <  DATEADD(DAY, 1, @DayStart);";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.ExecuteScalarAsync<int>(sql, new
        {
            StoreId = storeId,
            DayStart = dayStartUtc,
        }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns every live visit for a store whose ScheduledFor falls inside
    /// the half-open window <c>[fromUtc, untilUtc)</c>. Used by the monthly
    /// calendar view. Cancelled visits are included so the calendar can
    /// render them struck-through; soft-deleted rows are never returned.
    /// </summary>
    public async Task<IReadOnlyList<Visit>> GetForStoreByRangeAsync(
        Guid storeId,
        DateTimeOffset fromUtc,
        DateTimeOffset untilUtc,
        CancellationToken ct = default)
    {
        if (untilUtc <= fromUtc)
        {
            throw new ArgumentException("untilUtc must be greater than fromUtc", nameof(untilUtc));
        }

        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Visit
            WHERE StoreId = @StoreId
              AND DeletedAt IS NULL
              AND ScheduledFor >= @FromUtc
              AND ScheduledFor <  @UntilUtc
            ORDER BY ScheduledFor ASC;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QueryAsync<Visit>(sql, new
        {
            StoreId = storeId,
            FromUtc = fromUtc,
            UntilUtc = untilUtc,
        }, ct: ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(Visit entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        const string sql = @"
            INSERT INTO vp.Visit (
                StoreId, ScheduledFor, StartedAt, CompletedAt, Status,
                DriverUserId, CollectedBagsCount, Notes,
                ApprovalStatus, RequestedByUserId, AutoApprovedAt)
            OUTPUT INSERTED.Id
            VALUES (
                @StoreId, @ScheduledFor, @StartedAt, @CompletedAt, @Status,
                @DriverUserId, @CollectedBagsCount, @Notes,
                @ApprovalStatus, @RequestedByUserId, @AutoApprovedAt);";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var id = await conn.ExecuteScalarAsync<Guid>(sql, entity, ct: ct).ConfigureAwait(false);
        _logger.LogInformation(
            "Visit {VisitId} inserted (store {StoreId}, scheduled {ScheduledFor:u}, approval {Approval})",
            id, entity.StoreId, entity.ScheduledFor, entity.ApprovalStatus ?? "approved-legacy");
        return id;
    }

    /// <summary>
    /// Insert a visit inside the caller's SQL transaction. Required by the
    /// CreateVisit handler so the row and its outbox event commit atomically.
    /// </summary>
    public async Task<Guid> InsertAsync(
        Visit entity,
        System.Data.IDbConnection connection,
        System.Data.IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
            INSERT INTO vp.Visit (
                StoreId, ScheduledFor, StartedAt, CompletedAt, Status,
                DriverUserId, CollectedBagsCount, Notes,
                ApprovalStatus, RequestedByUserId, AutoApprovedAt)
            OUTPUT INSERTED.Id
            VALUES (
                @StoreId, @ScheduledFor, @StartedAt, @CompletedAt, @Status,
                @DriverUserId, @CollectedBagsCount, @Notes,
                @ApprovalStatus, @RequestedByUserId, @AutoApprovedAt);";

        // OUTPUT INSERTED.Id is guaranteed to produce exactly one row, so the
        // scalar is never null — forgive the Dapper nullable annotation here.
        var id = await connection.ExecuteScalarAsync<Guid>(new CommandDefinition(
            sql, entity, transaction: transaction, cancellationToken: ct)).ConfigureAwait(false);

        _logger.LogInformation(
            "Visit {VisitId} inserted (tx) (store {StoreId}, scheduled {ScheduledFor:u}, approval {Approval})",
            id, entity.StoreId, entity.ScheduledFor, entity.ApprovalStatus ?? "approved-legacy");
        return id!;
    }

    /// <summary>
    /// Updates the mutable parts of a visit — status, timestamps, driver,
    /// notes. Uses optimistic-concurrency via <c>RowVersion</c>.
    /// </summary>
    /// <returns><see langword="true"/> on success; <see langword="false"/> when RowVersion mismatches.</returns>
    public async Task<bool> UpdateAsync(Visit entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        const string sql = @"
            UPDATE vp.Visit
            SET ScheduledFor       = @ScheduledFor,
                StartedAt          = @StartedAt,
                CompletedAt        = @CompletedAt,
                Status             = @Status,
                DriverUserId       = @DriverUserId,
                CollectedBagsCount = @CollectedBagsCount,
                Notes              = @Notes,
                ApprovalStatus     = @ApprovalStatus,
                RequestedByUserId  = @RequestedByUserId,
                AutoApprovedAt     = @AutoApprovedAt
            WHERE Id = @Id
              AND RowVersion = @RowVersion
              AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, entity, ct: ct).ConfigureAwait(false);
        return rows == 1;
    }

    /// <summary>
    /// Update a visit inside the caller's SQL transaction. Required by the
    /// Reschedule / Cancel / Approve handlers so the row change and its
    /// outbox event commit atomically.
    /// </summary>
    public async Task<bool> UpdateAsync(
        Visit entity,
        System.Data.IDbConnection connection,
        System.Data.IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
            UPDATE vp.Visit
            SET ScheduledFor       = @ScheduledFor,
                StartedAt          = @StartedAt,
                CompletedAt        = @CompletedAt,
                Status             = @Status,
                DriverUserId       = @DriverUserId,
                CollectedBagsCount = @CollectedBagsCount,
                Notes              = @Notes,
                ApprovalStatus     = @ApprovalStatus,
                RequestedByUserId  = @RequestedByUserId,
                AutoApprovedAt     = @AutoApprovedAt
            WHERE Id = @Id
              AND RowVersion = @RowVersion
              AND DeletedAt IS NULL;";

        var rows = await connection.ExecuteAsync(new CommandDefinition(
            sql, entity, transaction: transaction, cancellationToken: ct)).ConfigureAwait(false);

        if (rows == 1)
        {
            _logger.LogInformation(
                "Visit {VisitId} updated (tx) (store {StoreId}, status {Status}, approval {Approval})",
                entity.Id, entity.StoreId, entity.Status, entity.ApprovalStatus ?? "approved-legacy");
        }
        return rows == 1;
    }

    /// <inheritdoc />
    public async Task<bool> SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = @"
            UPDATE vp.Visit
            SET DeletedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
        if (rows == 1)
        {
            _logger.LogInformation("Visit {VisitId} soft-deleted", id);
            return true;
        }
        return false;
    }
}
