using MediatR;

namespace Vorespant.Application.Notifications.Commands;

/// <summary>Mark a single notification as read. No-op if already read.</summary>
/// <param name="ItemId">The inbox row id returned by the inbox listing.</param>
public sealed record MarkReadCommand(Guid ItemId) : IRequest<Unit>;

/// <summary>
/// Mark every unread notification for the caller as read in one statement.
/// Returns the number of rows that transitioned (0 is a legal outcome).
/// </summary>
public sealed record MarkAllReadCommand : IRequest<int>;
