using MediatR;
using Vorespant.Application.Notifications.Ports;
using Vorespant.Application.Ports;

namespace Vorespant.Application.Notifications.Queries;

/// <summary>
/// Handles <see cref="GetUnreadCountQuery"/>. Delegates to the repository which
/// runs a single <c>COUNT(*) WHERE ReadUtc IS NULL</c> — filtered index on the
/// table makes this effectively free.
/// </summary>
public sealed class GetUnreadCountQueryHandler : IRequestHandler<GetUnreadCountQuery, int>
{
    private readonly INotificationInboxRepository _inbox;
    private readonly IUserContext _user;

    public GetUnreadCountQueryHandler(INotificationInboxRepository inbox, IUserContext user)
    {
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _user = user ?? throw new ArgumentNullException(nameof(user));
    }

    public Task<int> Handle(GetUnreadCountQuery request, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        return _inbox.GetUnreadCountAsync(_user.UserId, ct);
    }
}
