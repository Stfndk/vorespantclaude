using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Messaging;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Handles <see cref="RescheduleVisitCommand"/>. Loads the aggregate, applies
/// <c>Reschedule</c> (which drops it back to Requested), re-runs GAP-002
/// against the new date, then persists + outboxes the events atomically.
/// </summary>
/// <remarks>
/// <para>
/// Re-evaluation on reschedule is deliberate — otherwise moving an
/// auto-approved visit inside the 48h window would silently keep it approved.
/// GAP-002 is defined per-pickup-date, so each date change restarts the rule.
/// </para>
/// <para>
/// Authorisation: the caller must have access to the owning store. DRS staff
/// pass via the <c>*</c> wildcard on <see cref="IUserContext.CanAccessStore"/>.
/// </para>
/// </remarks>
public sealed class RescheduleVisitCommandHandler : IRequestHandler<RescheduleVisitCommand, VisitDto>
{
    private readonly IVisitRepository _visits;
    private readonly IVisitCapacityService _capacity;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<RescheduleVisitCommandHandler> _log;

    public RescheduleVisitCommandHandler(
        IVisitRepository visits,
        IVisitCapacityService capacity,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<RescheduleVisitCommandHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _capacity = capacity ?? throw new ArgumentNullException(nameof(capacity));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<VisitDto> Handle(RescheduleVisitCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var visit = await _visits.GetByIdAsync(request.VisitId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Visit {request.VisitId} not found");

        if (!_user.CanAccessStore(visit.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to reschedule visit {VisitId} on store {StoreId} they don't belong to",
                _user.UserId, request.VisitId, visit.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {visit.StoreId}");
        }

        var nowUtc = _clock.UtcNow;
        var newScheduled = request.NewScheduledForUtc.ToUniversalTime();

        // Parse the user id from the token — falls back to Empty for service
        // callers. Discard-assign the bool TryParse result because the
        // fall-through-to-Empty semantics are exactly what we want; CA1806
        // otherwise flags the ignored return.
        _ = Guid.TryParse(_user.UserId, out var actorUserId);
        var actorRole = _user.Persona;

        // 1. Drop back to Requested with the new date.
        visit.Reschedule(
            newScheduledForUtc: newScheduled,
            actorUserId: actorUserId,
            actorRole: actorRole,
            reason: request.Reason,
            occurredAtUtc: nowUtc);

        // 2. Re-run GAP-002 for the new pickup date.
        var dayStartUtc = new DateTimeOffset(newScheduled.UtcDateTime.Date, TimeSpan.Zero);
        var leadTime = newScheduled - nowUtc;
        var clearsLeadTime = leadTime >= CreateVisitCommandHandler.AutoApproveLeadTime;
        var hasCapacity = await _capacity.HasCapacityAsync(visit.StoreId, dayStartUtc, ct).ConfigureAwait(false);

        var reason = (clearsLeadTime, hasCapacity) switch
        {
            (false, _) => $"Rescheduled to {(int)leadTime.TotalHours}h before pickup — requires DRS approval (<48h window).",
            (true, false) => "Rescheduled to a day with no remaining capacity — requires DRS approval.",
            _ => null,
        };

        visit.EvaluateAutoApprove(
            clearsAutoApprove: clearsLeadTime && hasCapacity,
            reason: reason,
            occurredAtUtc: nowUtc);

        // 3. Persist + outbox atomically.
        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var ok = await _visits.UpdateAsync(visit, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        if (!ok)
        {
            // Stale RowVersion — map to the same code the API surfaces on conflict.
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
            "Visit {VisitId} rescheduled to {ScheduledFor:u} (status {Status}, capacity {HasCapacity})",
            visit.Id, visit.ScheduledFor, visit.Status, hasCapacity);

        return VisitDto.From(visit);
    }
}
