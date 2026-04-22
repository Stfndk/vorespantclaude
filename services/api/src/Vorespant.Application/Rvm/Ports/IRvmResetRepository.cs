using System.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Ports;

/// <summary>
/// Application-layer port for RVM reset persistence and GAP-003 quota
/// enforcement. The quota check and reset-row insert are split across
/// distinct methods so handlers can run the quota check first (under
/// transaction) and short-circuit before the DIS round-trip if the cap
/// is already consumed.
/// </summary>
public interface IRvmResetRepository
{
    /// <summary>
    /// GAP-003 atomic quota reserve. Atomically increments the per-RVM daily
    /// counter for <paramref name="quotaDayLocal"/> (Europe/Copenhagen local
    /// date) iff the counter is strictly below <paramref name="dailyCap"/>,
    /// in a single UPSERT statement. Returns the post-increment counter on
    /// success; returns <c>null</c> when the cap has already been reached —
    /// the caller must raise <see cref="RvmQuotaExceededException"/>.
    /// </summary>
    /// <remarks>
    /// The critical SQL shape is a single round-trip MERGE (or
    /// INSERT...ON CONFLICT) with a <c>WHERE counter &lt; @dailyCap</c>
    /// guard on the UPDATE branch, so concurrent callers cannot both win
    /// the last slot. See the implementation docstring for the exact
    /// statement.
    /// </remarks>
    Task<int?> TryReserveQuotaAsync(
        string rvmSerial,
        DateOnly quotaDayLocal,
        int dailyCap,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// How many resets the RVM has consumed on <paramref name="quotaDayLocal"/>.
    /// Used by <c>GET /api/v1/rvm/{id}/status</c> to surface remaining quota
    /// without incrementing the counter.
    /// </summary>
    Task<int> GetUsedResetsAsync(
        string rvmSerial,
        DateOnly quotaDayLocal,
        CancellationToken ct = default);

    /// <summary>
    /// Persist a reset attempt inside the caller's transaction. Returns the
    /// DB-assigned id.
    /// </summary>
    Task<Guid> InsertAsync(
        RvmReset reset,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// Stamp outcome + completion timestamp + failure reason on a reset row
    /// once DIS acknowledges (or times out). Idempotent on matching outcome.
    /// </summary>
    Task<bool> StampOutcomeAsync(
        Guid resetId,
        RvmResetOutcome outcome,
        DateTimeOffset completedAtUtc,
        string? failureReason,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// Reset history for a store within the last <paramref name="windowDays"/>.
    /// Ordered by <c>RequestedAt</c> descending.
    /// </summary>
    Task<IReadOnlyList<RvmReset>> ListRecentForStoreAsync(
        Guid storeId,
        int windowDays,
        CancellationToken ct = default);
}
