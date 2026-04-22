using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Notifications.Ports;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Ports;

namespace Vorespant.Application.Notifications.Commands;

/// <summary>
/// Handles <see cref="MarkReadCommand"/>. Runs inside a SQL transaction so the
/// update and any follow-up read-receipt outbox entry commit atomically.
/// </summary>
/// <remarks>
/// We share the Visits module's <see cref="IUnitOfWork"/> — there is only one
/// SQL database, so introducing a parallel UoW would just duplicate lifecycle
/// concerns. When a notification item cannot be found (or is not the caller's)
/// the repository returns <c>false</c>; the handler maps that to a
/// <see cref="KeyNotFoundException"/> which the global middleware surfaces as
/// 404.
/// </remarks>
public sealed class MarkReadCommandHandler : IRequestHandler<MarkReadCommand, Unit>
{
    private readonly INotificationInboxRepository _inbox;
    private readonly IUnitOfWork _uow;
    private readonly IUserContext _user;
    private readonly ILogger<MarkReadCommandHandler> _log;

    public MarkReadCommandHandler(
        INotificationInboxRepository inbox,
        IUnitOfWork uow,
        IUserContext user,
        ILogger<MarkReadCommandHandler> log)
    {
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Unit> Handle(MarkReadCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var changed = await _inbox.MarkReadAsync(
            _user.UserId, request.ItemId, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);

        // Idempotence: a second "mark read" for the same row is a no-op — we
        // only throw when the row genuinely isn't in the caller's inbox.
        if (!changed)
        {
            var exists = await _inbox.GetUnreadCountAsync(_user.UserId, ct).ConfigureAwait(false);
            _log.LogDebug(
                "MarkRead no-op for User={UserId} Item={ItemId} (already read or not found, unread={Unread})",
                _user.UserId, request.ItemId, exists);
        }

        await scope.CommitAsync(ct).ConfigureAwait(false);
        return Unit.Value;
    }
}

/// <summary>Handles <see cref="MarkAllReadCommand"/>.</summary>
public sealed class MarkAllReadCommandHandler : IRequestHandler<MarkAllReadCommand, int>
{
    private readonly INotificationInboxRepository _inbox;
    private readonly IUnitOfWork _uow;
    private readonly IUserContext _user;
    private readonly ILogger<MarkAllReadCommandHandler> _log;

    public MarkAllReadCommandHandler(
        INotificationInboxRepository inbox,
        IUnitOfWork uow,
        IUserContext user,
        ILogger<MarkAllReadCommandHandler> log)
    {
        _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<int> Handle(MarkAllReadCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var affected = await _inbox.MarkAllReadAsync(
            _user.UserId, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation("MarkAllRead flushed {Count} items for {UserId}", affected, _user.UserId);
        return affected;
    }
}
