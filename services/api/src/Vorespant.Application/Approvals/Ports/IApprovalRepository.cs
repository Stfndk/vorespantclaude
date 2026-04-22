using System.Data;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Domain.Approvals;

namespace Vorespant.Application.Approvals.Ports;

/// <summary>
/// Persistence boundary for the generic approval-request aggregate. Writes
/// participate in the caller's outbox transaction; reads open short-lived
/// connections.
/// </summary>
public interface IApprovalRepository
{
    /// <summary>
    /// Insert a newly-raised <see cref="ApprovalRequest"/>. Returns the
    /// surrogate identifier the aggregate already generated.
    /// </summary>
    Task<Guid> InsertAsync(
        ApprovalRequest request,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>Load an aggregate by id, or <c>null</c> if missing/soft-deleted.</summary>
    Task<ApprovalRequest?> GetAsync(
        Guid id,
        CancellationToken ct = default);

    /// <summary>
    /// Persist a decision (status + decider + note + row-version). Throws
    /// <see cref="InvalidOperationException"/> with message "modified" when the
    /// row-version is stale — the global middleware translates that into a
    /// 409 Conflict with <c>concurrency_conflict</c>.
    /// </summary>
    Task UpdateDecisionAsync(
        ApprovalRequest request,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// List pending approvals visible to the caller. <paramref name="storeIds"/>
    /// scopes the query; passing <c>null</c> means "no store filter"
    /// (DRS-workforce wildcard). Passing an empty list returns no rows.
    /// </summary>
    Task<IReadOnlyList<ApprovalDto>> ListPendingAsync(
        IReadOnlyList<string>? storeIds,
        int limit,
        CancellationToken ct = default);

    /// <summary>Summary counters for the caller's pending approvals.</summary>
    Task<ApprovalSummaryDto> GetPendingSummaryAsync(
        IReadOnlyList<string>? storeIds,
        CancellationToken ct = default);
}
