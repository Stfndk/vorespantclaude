using System.Data;
using Vorespant.Application.Notifications.Dtos;

namespace Vorespant.Application.Notifications.Ports;

/// <summary>
/// Persistence boundary for the per-user notification inbox. Reads are
/// open-connection; writes participate in the caller's outbox transaction so a
/// "mark read" never silently drops if the downstream publish fails.
/// </summary>
public interface INotificationInboxRepository
{
    /// <summary>
    /// Fetch a page of notifications for the caller. Implementations use the
    /// opaque <paramref name="cursor"/> to resolve the last-seen row and return
    /// the next slice newest-first. The <paramref name="pageSize"/> is
    /// clamped inside the implementation (1..100) so a malformed cursor
    /// cannot DoS the DB.
    /// </summary>
    Task<NotificationInboxPageDto> GetPageAsync(
        string userId,
        string? cursor,
        int pageSize,
        bool onlyUnread,
        CancellationToken ct = default);

    /// <summary>Return the count of unread items for the caller.</summary>
    Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Mark a single row as read. Returns <c>true</c> if the row belonged to
    /// the caller and transitioned from unread to read; <c>false</c> if the
    /// row did not exist, was already read, or was scoped to a different user
    /// (the handler maps that to a 404).
    /// </summary>
    Task<bool> MarkReadAsync(
        string userId,
        Guid itemId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// Mark every unread item for the caller as read in one statement.
    /// Returns the number of rows that transitioned.
    /// </summary>
    Task<int> MarkAllReadAsync(
        string userId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);
}
