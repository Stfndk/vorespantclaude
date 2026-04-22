using MediatR;
using Vorespant.Application.Notifications.Dtos;

namespace Vorespant.Application.Notifications.Queries;

/// <summary>
/// Paginated fetch of the caller's inbox. Identity comes from the ambient
/// <c>IUserContext</c>; the query only carries paging + filter knobs.
/// </summary>
/// <param name="Cursor">Opaque cursor returned by the previous page, or <c>null</c> for the first page.</param>
/// <param name="PageSize">Desired page size. Clamped to 1..100 in the repository.</param>
/// <param name="OnlyUnread">When <c>true</c>, return only unread items — used by the badge-expanded drawer.</param>
public sealed record GetInboxQuery(
    string? Cursor,
    int PageSize,
    bool OnlyUnread) : IRequest<NotificationInboxPageDto>;
