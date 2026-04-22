namespace Vorespant.Application.Approvals.Dtos;

/// <summary>
/// A single approval request as rendered in the pending list or on the detail
/// screen. Stable contract the mobile and web clients bind against.
/// </summary>
public sealed record ApprovalDto(
    Guid Id,
    string StoreId,
    string Subject,
    string Reason,
    string? Detail,
    string Status,
    string RaisedByUserId,
    string? DecidedByUserId,
    string? DecisionNote,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? DecidedUtc);

/// <summary>Aggregate counters surfaced alongside the pending list.</summary>
public sealed record ApprovalSummaryDto(
    int PendingCount,
    DateTimeOffset? OldestPendingUtc);

/// <summary>Page of approvals + the matching summary snapshot.</summary>
public sealed record ApprovalListDto(
    IReadOnlyList<ApprovalDto> Items,
    ApprovalSummaryDto Summary);
