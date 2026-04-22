using MediatR;

namespace Vorespant.Application.Notifications.Queries;

/// <summary>
/// Lightweight badge refresh — returns the caller's unread notification count.
/// Polled frequently by the mobile/web shells (every 60s); kept as a separate
/// query so the heavier inbox page can be avoided on the badge path.
/// </summary>
public sealed record GetUnreadCountQuery : IRequest<int>;
