using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Notifications.Dtos;

/// <summary>
/// A single notification item in the caller's inbox. The payload intentionally
/// keeps only the fields the UI renders (title, body, category, severity, link)
/// — the fully-typed event is still available on the outbox for audit.
/// </summary>
/// <param name="Id">Surrogate identifier for the inbox row (not the event id).</param>
/// <param name="Category">One of <see cref="NotificationCategories"/>.</param>
/// <param name="Severity">One of <see cref="NotificationSeverities"/>.</param>
/// <param name="Title">Short, localised headline used as the list-row label.</param>
/// <param name="Body">Optional longer description. <c>null</c> if the UI only shows the title.</param>
/// <param name="DeepLink">Optional client-side route the item should open when tapped.</param>
/// <param name="StoreId">The store scope of the notification, or <c>null</c> for account-wide items.</param>
/// <param name="CreatedUtc">When the item was enqueued for the user.</param>
/// <param name="ReadUtc">Non-null once the user has acknowledged the item.</param>
public sealed record NotificationItemDto(
    Guid Id,
    string Category,
    string Severity,
    string Title,
    string? Body,
    string? DeepLink,
    string? StoreId,
    DateTimeOffset CreatedUtc,
    DateTimeOffset? ReadUtc);

/// <summary>
/// Page of notification items + metadata the client uses to build infinite-scroll.
/// </summary>
/// <param name="Items">The ordered slice of notifications (newest first).</param>
/// <param name="UnreadCount">Total unread items in the caller's inbox (not just on this page).</param>
/// <param name="NextCursor">
/// Opaque cursor to pass back to request the next page. <c>null</c> when the
/// caller has reached the end of the feed.
/// </param>
public sealed record NotificationInboxPageDto(
    IReadOnlyList<NotificationItemDto> Items,
    int UnreadCount,
    string? NextCursor);
