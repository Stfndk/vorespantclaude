namespace Vorespant.Notifications.Worker.Inbox;

/// <summary>
/// GAP-007 user-facing notification taxonomy. Stable int values are persisted in
/// <c>vp.Notification.Category</c> and mirrored on the API side — adding a value is a
/// coordinated change across the worker, the API <c>NotificationCategory</c> enum, and the
/// clients. Do not reorder existing values.
/// </summary>
public enum NotificationCategory
{
    SystemAlert       = 0,
    VisitUpdate       = 1,
    ApprovalDecision  = 2,
    ApprovalRaised    = 3,
    RvmAlert          = 4,
    ServiceCase       = 5,
    ContentRelease    = 6,
    Announcement      = 7,
}

/// <summary>
/// User-facing severity. Drives the channel suppression rules in the
/// <c>NotificationDispatcher</c> (critical overrides quiet hours).
/// </summary>
public enum NotificationSeverity
{
    Info     = 0,
    Warning  = 1,
    Critical = 2,
}
