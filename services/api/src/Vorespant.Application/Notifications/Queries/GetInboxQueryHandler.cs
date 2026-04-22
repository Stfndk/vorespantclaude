using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Notifications.Dtos;
using Vorespant.Application.Notifications.Ports;
using Vorespant.Application.Ports;

namespace Vorespant.Application.Notifications.Queries;

/// <summary>
/// Handles <see cref="GetInboxQuery"/>. Scope is per-caller — the inbox table
/// keys on <c>UserId</c>, so there is no cross-store authZ concern.
/// </summary>
public sealed class GetInboxQueryHandler : IRequestHandler<GetInboxQuery, NotificationInboxPageDto>
{
    private readonly INotificationInboxRepository _inbox;
    private readonly IUserContext _user;
    private readonly ILogger<GetInboxQueryHandler> _log;

    public GetInboxQueryHandler(
        INotificationInboxRepository inbox,
        IUserContext user,
        ILogger<GetInboxQueryHandler> log)
    {
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public Task<NotificationInboxPageDto> Handle(GetInboxQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        _log.LogDebug(
            "Inbox fetch UserId={UserId} PageSize={PageSize} OnlyUnread={OnlyUnread} Cursor={HasCursor}",
            _user.UserId, request.PageSize, request.OnlyUnread, request.Cursor is not null);

        return _inbox.GetPageAsync(_user.UserId, request.Cursor, request.PageSize, request.OnlyUnread, ct);
    }
}
