using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain.Visits;
using Vorespant.Messaging;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Orchestrates the CreateVisit flow: authorise the store access, construct
/// the aggregate, evaluate GAP-002 auto-approve, write the row + drain
/// domain events onto the outbox inside a single SQL transaction.
/// </summary>
/// <remarks>
/// <para>
/// Auto-approve clears when BOTH:
///   1. ScheduledFor ≥ now + 48h, AND
///   2. Store still has capacity for that day (<see cref="IVisitCapacityService"/>).
/// </para>
/// <para>
/// The write side wraps the repository INSERT and the outbox ENQUEUE in the
/// same transaction so a crash between the two is impossible — that's the
/// whole point of the transactional-outbox pattern we committed to in
/// COMP-012 TASK-002.
/// </para>
/// </remarks>
public sealed class CreateVisitCommandHandler : IRequestHandler<CreateVisitCommand, VisitDto>
{
    /// <summary>GAP-002 threshold — auto-approve only when lead time clears this.</summary>
    public static readonly TimeSpan AutoApproveLeadTime = TimeSpan.FromHours(48);

    /// <summary>Service Bus topic that visit events publish to (matches servicebus.bicep).</summary>
    public const string VisitEventsTopic = "visit-events";

    private readonly IVisitRepository _visits;
    private readonly IVisitCapacityService _capacity;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<CreateVisitCommandHandler> _log;

    public CreateVisitCommandHandler(
        IVisitRepository visits,
        IVisitCapacityService capacity,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<CreateVisitCommandHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _capacity = capacity ?? throw new ArgumentNullException(nameof(capacity));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<VisitDto> Handle(CreateVisitCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. AuthZ — the store must be in the caller's allowed list (DRS staff get a wildcard).
        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to create a visit for store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        // 2. Build the aggregate in Requested state.
        var nowUtc = _clock.UtcNow;
        var visit = Visit.RequestNew(
            storeId: request.StoreId,
            scheduledForUtc: request.ScheduledForUtc.ToUniversalTime(),
            requestedByUserId: request.RequestedByUserId,
            occurredAtUtc: nowUtc);

        // 3. Apply GAP-002 — lead time + capacity.
        var dayStartUtc = new DateTimeOffset(
            request.ScheduledForUtc.UtcDateTime.Date, TimeSpan.Zero);
        var leadTime = request.ScheduledForUtc - nowUtc;
        var clearsLeadTime = leadTime >= AutoApproveLeadTime;
        var hasCapacity = await _capacity.HasCapacityAsync(request.StoreId, dayStartUtc, ct).ConfigureAwait(false);

        var reason = (clearsLeadTime, hasCapacity) switch
        {
            (false, _) => $"Request created {(int)leadTime.TotalHours}h before pickup — requires DRS approval (<48h window).",
            (true, false) => "Store has no remaining capacity on the requested day — requires DRS approval.",
            _ => null,
        };

        visit.EvaluateAutoApprove(
            clearsAutoApprove: clearsLeadTime && hasCapacity,
            reason: reason,
            occurredAtUtc: nowUtc);

        // 4. Single transaction: INSERT visit + ENQUEUE each raised event to the outbox.
        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var id = await _visits.InsertAsync(visit, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        visit.AssignId(id);

        // The Requested→(Auto|Pending) event was raised with Id=Empty; re-raise
        // with the real id so downstream subscribers receive the correct VisitId.
        // Cheapest approach: drain, stamp, re-enqueue.
        foreach (var evt in visit.DomainEvents)
        {
            var stamped = evt with { VisitId = id };
            await _publisher.EnqueueAsync(
                VisitEventsTopic,
                stamped,
                scope.Connection,
                scope.Transaction,
                ct).ConfigureAwait(false);
        }
        visit.ClearDomainEvents();

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Visit {VisitId} created for store {StoreId} — status {Status}, leadHours {LeadHours}, capacity {HasCapacity}",
            id, request.StoreId, visit.Status, (int)leadTime.TotalHours, hasCapacity);

        return VisitDto.From(visit);
    }
}
