namespace Vorespant.Domain.Visits;

/// <summary>
/// Visit aggregate root — the domain model for a pickup visit. Encapsulates
/// the state machine (<see cref="VisitDomainStatus"/>) and its invariants;
/// persistence is delegated to the Application layer's <c>IVisitRepository</c>
/// adapter which maps this aggregate onto the <c>vp.Visit</c> row.
/// </summary>
/// <remarks>
/// <para>
/// Keeping the state-machine logic inside the aggregate (rather than scattered
/// across command handlers) is a deliberate choice: every transition runs
/// through <see cref="Transition"/>, every invariant is checked in one place,
/// and unit tests exercise real domain logic without standing up MediatR or
/// the DB. The handlers become thin orchestration shells.
/// </para>
/// <para>
/// <see cref="DomainEvents"/> is a purely in-process buffer of
/// <see cref="VisitStateChangedEvent"/> records produced during the current
/// handler invocation — the handler drains it and enqueues each event onto
/// the transactional outbox after a successful DB write. Events are NEVER
/// published inline; that's the outbox's job.
/// </para>
/// </remarks>
public sealed class Visit
{
    private readonly List<VisitStateChangedEvent> _domainEvents = new();

    /// <summary>Database id of the visit. <see cref="Guid.Empty"/> on an unsaved aggregate.</summary>
    public Guid Id { get; private set; }

    /// <summary>Row id of the owning <c>vp.Store</c>.</summary>
    public Guid StoreId { get; private set; }

    /// <summary>Requested pickup time. Always UTC.</summary>
    public DateTimeOffset ScheduledFor { get; private set; }

    /// <summary>Current domain state — overlays the persisted Status + ApprovalStatus.</summary>
    public VisitDomainStatus Status { get; private set; }

    /// <summary>User id of whoever pressed the Request button. Captured for audit.</summary>
    public Guid RequestedByUserId { get; private set; }

    /// <summary>Optional free-text note — used for cancellation reasons, approval reasons, etc.</summary>
    public string? Notes { get; private set; }

    /// <summary>When the auto-approve rule cleared the request. Null unless status is AutoApproved.</summary>
    public DateTimeOffset? AutoApprovedAt { get; private set; }

    /// <summary>Optimistic-concurrency token echoed back from the DB.</summary>
    public byte[]? RowVersion { get; private set; }

    /// <summary>Events raised during the current in-process transition.</summary>
    public IReadOnlyList<VisitStateChangedEvent> DomainEvents => _domainEvents;

    /// <summary>Clear the event buffer after the handler has drained it into the outbox.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Factory — create a brand-new visit in the <see cref="VisitDomainStatus.Requested"/>
    /// state. Does NOT apply the auto-approve rule; call
    /// <see cref="EvaluateAutoApprove"/> after construction once capacity has
    /// been checked against the repository.
    /// </summary>
    public static Visit RequestNew(
        Guid storeId,
        DateTimeOffset scheduledForUtc,
        Guid requestedByUserId,
        DateTimeOffset occurredAtUtc)
    {
        if (storeId == Guid.Empty) throw new ArgumentException("Store id required", nameof(storeId));
        if (requestedByUserId == Guid.Empty) throw new ArgumentException("Requester required", nameof(requestedByUserId));
        if (scheduledForUtc.Offset != TimeSpan.Zero) throw new ArgumentException("ScheduledFor must be UTC", nameof(scheduledForUtc));

        var visit = new Visit
        {
            StoreId = storeId,
            ScheduledFor = scheduledForUtc,
            RequestedByUserId = requestedByUserId,
            Status = VisitDomainStatus.Requested,
        };

        visit.RaiseEvent(VisitDomainStatus.Unknown, VisitDomainStatus.Requested, occurredAtUtc, null, requestedByUserId, actorRole: null);
        return visit;
    }

    /// <summary>
    /// Rehydrate an aggregate from persisted state — used by repositories when
    /// loading a row back from the DB. Does NOT raise a domain event.
    /// </summary>
    public static Visit Hydrate(
        Guid id,
        Guid storeId,
        DateTimeOffset scheduledFor,
        VisitDomainStatus status,
        Guid requestedByUserId,
        string? notes,
        DateTimeOffset? autoApprovedAt,
        byte[]? rowVersion) => new()
        {
            Id = id,
            StoreId = storeId,
            ScheduledFor = scheduledFor,
            Status = status,
            RequestedByUserId = requestedByUserId,
            Notes = notes,
            AutoApprovedAt = autoApprovedAt,
            RowVersion = rowVersion,
        };

    /// <summary>
    /// Called by repositories after INSERT to stamp the generated id onto the
    /// aggregate. Handlers should use the repository's returned id rather than
    /// reading <see cref="Id"/> before save.
    /// </summary>
    public void AssignId(Guid id)
    {
        if (Id != Guid.Empty) throw new InvalidOperationException("Id already assigned");
        Id = id;
    }

    /// <summary>
    /// Apply GAP-002. Call after <see cref="RequestNew"/> with the outcome of
    /// the capacity + lead-time checks already performed by the handler.
    /// </summary>
    /// <param name="clearsAutoApprove">
    /// <c>true</c> if lead time ≥ 48h AND capacity is available — transitions
    /// to <see cref="VisitDomainStatus.AutoApproved"/>. Otherwise moves to
    /// <see cref="VisitDomainStatus.PendingApproval"/>.
    /// </param>
    /// <param name="reason">Optional reason string — stored in Notes on PendingApproval.</param>
    /// <param name="occurredAtUtc">Clock value recorded on the event.</param>
    public void EvaluateAutoApprove(bool clearsAutoApprove, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureStatus(VisitDomainStatus.Requested, "evaluate-auto-approve");

        if (clearsAutoApprove)
        {
            AutoApprovedAt = occurredAtUtc;
            Transition(VisitDomainStatus.AutoApproved, reason, RequestedByUserId, null, occurredAtUtc);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(reason)) Notes = reason;
            Transition(VisitDomainStatus.PendingApproval, reason, RequestedByUserId, null, occurredAtUtc);
        }
    }

    /// <summary>
    /// DRS staff manually approves a pending request (GAP-002 escape hatch).
    /// </summary>
    public void ApproveByStaff(Guid staffUserId, string staffRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureStatus(VisitDomainStatus.PendingApproval, "staff-approve");
        if (!string.IsNullOrWhiteSpace(reason)) Notes = reason;
        Transition(VisitDomainStatus.AutoApproved, reason, staffUserId, staffRole, occurredAtUtc);
    }

    /// <summary>
    /// Move an approved visit into the scheduler's hands. Today called by the
    /// Approve handler (there's no dispatcher yet); once COMP-008 ships this
    /// transitions via the jobs service instead.
    /// </summary>
    public void MarkScheduled(Guid actorUserId, string? actorRole, DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(new[] { VisitDomainStatus.AutoApproved }, "mark-scheduled");
        Transition(VisitDomainStatus.Scheduled, null, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>
    /// Reschedule a non-terminal visit. The aggregate returns to
    /// <see cref="VisitDomainStatus.Requested"/> so the handler re-applies the
    /// auto-approve rule for the new date — staying in AutoApproved when the
    /// new date wasn't re-evaluated would be a silent bug.
    /// </summary>
    public void Reschedule(
        DateTimeOffset newScheduledForUtc,
        Guid actorUserId,
        string? actorRole,
        string? reason,
        DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(
            new[] { VisitDomainStatus.AutoApproved, VisitDomainStatus.PendingApproval, VisitDomainStatus.Scheduled },
            "reschedule");
        if (newScheduledForUtc.Offset != TimeSpan.Zero) throw new ArgumentException("newScheduledForUtc must be UTC", nameof(newScheduledForUtc));

        ScheduledFor = newScheduledForUtc;
        AutoApprovedAt = null;
        if (!string.IsNullOrWhiteSpace(reason)) Notes = reason;
        Transition(VisitDomainStatus.Requested, reason, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>Cancel a visit that hasn't already completed. Terminal.</summary>
    public void Cancel(Guid actorUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(
            new[]
            {
                VisitDomainStatus.Requested,
                VisitDomainStatus.AutoApproved,
                VisitDomainStatus.PendingApproval,
                VisitDomainStatus.Scheduled,
            },
            "cancel");

        if (!string.IsNullOrWhiteSpace(reason)) Notes = reason;
        Transition(VisitDomainStatus.Cancelled, reason, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>Mark a scheduled visit as completed — driver filed the pickup.</summary>
    public void Complete(Guid actorUserId, string? actorRole, DateTimeOffset occurredAtUtc)
    {
        EnsureStatus(VisitDomainStatus.Scheduled, "complete");
        Transition(VisitDomainStatus.Completed, null, actorUserId, actorRole, occurredAtUtc);
    }

    // ------------------------------------------------------------------
    //  Internals
    // ------------------------------------------------------------------

    private void Transition(
        VisitDomainStatus next,
        string? reason,
        Guid? actorUserId,
        string? actorRole,
        DateTimeOffset occurredAtUtc)
    {
        var previous = Status;
        Status = next;
        RaiseEvent(previous, next, occurredAtUtc, reason, actorUserId, actorRole);
    }

    private void RaiseEvent(
        VisitDomainStatus previous,
        VisitDomainStatus next,
        DateTimeOffset occurredAtUtc,
        string? reason,
        Guid? actorUserId,
        string? actorRole)
    {
        _domainEvents.Add(new VisitStateChangedEvent(
            VisitId: Id,
            StoreId: StoreId,
            PreviousStatus: previous,
            NewStatus: next,
            ScheduledFor: ScheduledFor,
            Reason: reason,
            ActorUserId: actorUserId,
            ActorRole: actorRole,
            OccurredAt: occurredAtUtc));
    }

    private void EnsureStatus(VisitDomainStatus required, string operation)
    {
        if (Status != required)
        {
            throw new VisitStateException(
                code: $"visit_invalid_transition_{operation}",
                message: $"Cannot {operation} a visit in status {Status}; expected {required}");
        }
    }

    private void EnsureOneOf(IReadOnlyCollection<VisitDomainStatus> allowed, string operation)
    {
        if (!allowed.Contains(Status))
        {
            var allowedList = string.Join(",", allowed);
            throw new VisitStateException(
                code: $"visit_invalid_transition_{operation}",
                message: $"Cannot {operation} a visit in status {Status}; expected one of [{allowedList}]");
        }
    }
}
