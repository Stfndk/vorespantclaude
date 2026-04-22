namespace Vorespant.Notifications.Worker.Events;

/// <summary>
/// Local mirrors of the domain events the API emits onto Service Bus topics via the outbox.
/// The worker owns its own DTOs because it's a separate deployable — coupling to the API's
/// domain types would force a redeploy every time an unrelated domain field changes.
/// Field names and shapes must match the API's serialisation contract exactly.
/// </summary>
public static class DomainEvents
{
    /// <summary>
    /// Emitted when an <c>ApprovalRequest</c> is decided (approved / rejected / withdrawn).
    /// Source topic: <c>approval-events</c>.
    /// </summary>
    public sealed record ApprovalDecided(
        Guid ApprovalId,
        string Subject,
        Guid SubjectId,
        string StoreId,
        string RaisedByUserId,
        string? DecidedByUserId,
        string Decision,               // approved | rejected | withdrawn
        string? DecisionNote,
        DateTimeOffset DecidedAtUtc);

    /// <summary>
    /// Emitted when a <c>Visit</c> transitions (Requested → PendingApproval | AutoApproved | Scheduled | Completed | Cancelled).
    /// Source topic: <c>visit-events</c>.
    /// </summary>
    public sealed record VisitStateChanged(
        Guid VisitId,
        string StoreId,
        string RequestedByUserId,
        string PreviousStatus,
        string NewStatus,
        DateTimeOffset ScheduledForUtc,
        string? StaffNote,
        DateTimeOffset ChangedAtUtc);

    /// <summary>
    /// Emitted when a <c>ServiceCase</c> transitions (Open → InProgress | Escalated | Resolved | Closed | Cancelled).
    /// Source topic: <c>servicecase-events</c>.
    /// </summary>
    public sealed record ServiceCaseStateChanged(
        Guid ServiceCaseId,
        string StoreId,
        string RvmSerial,
        string RaisedByUserId,
        string? AssignedToUserId,
        string PreviousStatus,
        string NewStatus,
        string Severity,               // p1 | p2 | p3
        string Summary,
        DateTimeOffset ChangedAtUtc);

    /// <summary>
    /// Emitted when an RVM reset finishes via the DIS adapter (success or failure).
    /// Source topic: <c>rvm-events</c>.
    /// </summary>
    public sealed record RvmResetCompleted(
        Guid ResetId,
        string RvmSerial,
        string StoreId,
        string PerformedByUserId,
        bool Success,
        string? FailureReason,
        DateTimeOffset CompletedAtUtc);

    /// <summary>
    /// Emitted by the admin tooling when an announcement is published. Triggers a broadcast
    /// into every matching user's inbox (per the audience filter).
    /// Source topic: <c>announcement-events</c>.
    /// </summary>
    public sealed record AnnouncementPublished(
        Guid AnnouncementId,
        string Title,
        string Body,
        string Audience,               // comma-separated role tokens, or "all"
        string? StoreFilter,           // optional storeId to restrict the fan-out
        string Severity,               // info | warning | critical
        DateTimeOffset PublishedAtUtc);
}
