namespace Vorespant.Notifications.Worker.Inbox;

/// <summary>
/// One row to be written into <c>vp.Notification</c> (the per-user inbox). Idempotency is
/// enforced on <c>(UserId, SourceTopic, SourceMessageId)</c> — a replayed Service Bus message
/// overwrites an existing row instead of producing a duplicate.
/// </summary>
public sealed record InboxRow(
    Guid Id,
    string UserId,
    NotificationCategory Category,
    NotificationSeverity Severity,
    string Title,
    string Body,
    string? StoreId,
    string SourceTopic,
    string SourceMessageId,
    string? ActionUrl,
    DateTimeOffset CreatedAtUtc);
