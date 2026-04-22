namespace Vorespant.Notifications.Worker.Models;

/// <summary>
/// Canonical notification envelope pushed onto the Service Bus <c>notifications</c> queue by the main API.
/// </summary>
public sealed record NotificationMessage(
    string NotificationId,
    string ContactId,
    string Category,        // rvm-alarm | approval | content | system-alert  (see GAP-007)
    string Severity,        // info | warning | critical
    string Title,
    string Body,
    IReadOnlyDictionary<string, string>? Data,
    DateTimeOffset QueuedAtUtc);

/// <summary>Outcome for a single channel dispatch attempt — used for logging/observability.</summary>
public sealed record ChannelOutcome(string Channel, bool Sent, string? Reason = null);
