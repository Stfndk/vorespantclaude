using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Messaging;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Handles <see cref="CancelVisitCommand"/>. Loads the aggregate, calls
/// <c>Cancel</c> (throws <c>VisitStateException</c> if already terminal), then
/// persists + outboxes the transition atomically.
/// </summary>
public sealed class CancelVisitCommandHandler : IRequestHandler<CancelVisitCommand, VisitDto>
{
    private readonly IVisitRepository _visits;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<CancelVisitCommandHandler> _log;

    public CancelVisitCommandHandler(
        IVisitRepository visits,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<CancelVisitCommandHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<VisitDto> Handle(CancelVisitCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var visit = await _visits.GetByIdAsync(request.VisitId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Visit {request.VisitId} not found");

        if (!_user.CanAccessStore(visit.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to cancel visit {VisitId} on store {StoreId} they don't belong to",
                _user.UserId, request.VisitId, visit.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {visit.StoreId}");
        }

        // TryParse's bool result is intentionally ignored — a non-Guid UserId
        // (e.g. service principal or test context) falls through to Guid.Empty,
        // which the audit layer records as "system". Discard-assign to appease
        // CA1806 while preserving the fall-through semantics.
        _ = Guid.TryParse(_user.UserId, out var actorUserId);
        var actorRole = _user.Persona;
        var nowUtc = _clock.UtcNow;

        visit.Cancel(actorUserId, actorRole, request.Reason, nowUtc);

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var ok = await _visits.UpdateAsync(visit, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        if (!ok)
        {
            throw new InvalidOperationException("Visit was modified by another caller — please refresh and retry.");
        }

        foreach (var evt in visit.DomainEvents)
        {
            await _publisher.EnqueueAsync(
                CreateVisitCommandHandler.VisitEventsTopic,
                evt,
                scope.Connection,
                scope.Transaction,
                ct).ConfigureAwait(false);
        }
        visit.ClearDomainEvents();

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Visit {VisitId} cancelled by {Actor} ({Role}) — reason: {Reason}",
            visit.Id, actorUserId, actorRole, request.Reason ?? "(none)");

        return VisitDto.From(visit);
    }
}
