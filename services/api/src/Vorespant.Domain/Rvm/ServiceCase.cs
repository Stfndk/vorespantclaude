namespace Vorespant.Domain.Rvm;

/// <summary>
/// ServiceCase aggregate root — the domain model for a service case opened
/// against a Tomra RVM. Encapsulates the lifecycle state machine
/// (<see cref="ServiceCaseStatus"/>) and its invariants; persistence is
/// delegated to the Application layer's <c>IServiceCaseRepository</c> adapter
/// which maps this aggregate onto the <c>rvm.ServiceCase</c> row.
/// </summary>
/// <remarks>
/// <para>
/// Legal transitions:
/// <code>
/// Open ──▶ InProgress ──▶ Resolved ──▶ Closed
///   │           │
///   │           └──▶ Escalated ──▶ Resolved ──▶ Closed
///   │
///   └──▶ Cancelled (terminal)
/// </code>
/// Any non-terminal state may be Cancelled. Closed and Cancelled are
/// terminal — no further transitions allowed.
/// </para>
/// <para>
/// Mirrors the <c>Visit</c> aggregate pattern: a private
/// <see cref="DomainEvents"/> buffer accumulates
/// <see cref="ServiceCaseStateChangedEvent"/>s as state changes happen;
/// command handlers drain the buffer and enqueue each event onto the
/// transactional outbox after a successful DB write. Events are NEVER
/// published inline.
/// </para>
/// </remarks>
public sealed class ServiceCase
{
    private readonly List<ServiceCaseStateChangedEvent> _domainEvents = new();

    /// <summary>Database id of the case. <see cref="Guid.Empty"/> on an unsaved aggregate.</summary>
    public Guid Id { get; private set; }

    /// <summary>Row id of the owning <c>vp.Store</c>.</summary>
    public Guid StoreId { get; private set; }

    /// <summary>Serial of the RVM the case is opened against — free-text (Tomra format).</summary>
    public string RvmSerial { get; private set; } = string.Empty;

    /// <summary>Current lifecycle state.</summary>
    public ServiceCaseStatus Status { get; private set; }

    /// <summary>Free-text description supplied by the operator when the case was opened.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>User id of whoever opened the case. Captured for audit.</summary>
    public Guid OpenedByUserId { get; private set; }

    /// <summary>Assigned DRS TSG / field tech (once picked up). Null until InProgress.</summary>
    public Guid? AssignedToUserId { get; private set; }

    /// <summary>Mirror Tomra ticket id, once the DIS adapter returns one. Null for cases that never round-trip to Tomra (e.g. cancelled before acceptance).</summary>
    public string? TomraTicketId { get; private set; }

    /// <summary>Last transition reason — stored for audit, surfaced in the detail view.</summary>
    public string? Reason { get; private set; }

    /// <summary>When the case was first opened. Always UTC.</summary>
    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>When the case reached a terminal state. Null for live cases.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Optimistic-concurrency token echoed back from the DB.</summary>
    public byte[]? RowVersion { get; private set; }

    /// <summary>Events raised during the current in-process transition.</summary>
    public IReadOnlyList<ServiceCaseStateChangedEvent> DomainEvents => _domainEvents;

    /// <summary>Clear the event buffer after the handler has drained it into the outbox.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>
    /// Factory — open a brand-new case in the <see cref="ServiceCaseStatus.Open"/>
    /// state. The Tomra ticket id is stamped on after the DIS adapter round-trip
    /// succeeds; pre-ticket cases still exist (operator saved, DIS call queued).
    /// </summary>
    public static ServiceCase OpenNew(
        Guid storeId,
        string rvmSerial,
        string description,
        Guid openedByUserId,
        string? actorRole,
        DateTimeOffset occurredAtUtc)
    {
        if (storeId == Guid.Empty) throw new ArgumentException("Store id required", nameof(storeId));
        if (openedByUserId == Guid.Empty) throw new ArgumentException("Opener required", nameof(openedByUserId));
        if (string.IsNullOrWhiteSpace(rvmSerial)) throw new ArgumentException("RVM serial required", nameof(rvmSerial));
        if (string.IsNullOrWhiteSpace(description)) throw new ArgumentException("Description required", nameof(description));
        if (occurredAtUtc.Offset != TimeSpan.Zero) throw new ArgumentException("occurredAtUtc must be UTC", nameof(occurredAtUtc));

        var @case = new ServiceCase
        {
            StoreId = storeId,
            RvmSerial = rvmSerial.Trim(),
            Description = description.Trim(),
            OpenedByUserId = openedByUserId,
            OpenedAt = occurredAtUtc,
            Status = ServiceCaseStatus.Open,
        };

        @case.RaiseEvent(
            previous: ServiceCaseStatus.Unknown,
            next: ServiceCaseStatus.Open,
            occurredAtUtc: occurredAtUtc,
            reason: null,
            actorUserId: openedByUserId,
            actorRole: actorRole);
        return @case;
    }

    /// <summary>
    /// Rehydrate an aggregate from persisted state — used by repositories when
    /// loading a row back from the DB. Does NOT raise a domain event.
    /// </summary>
    public static ServiceCase Hydrate(
        Guid id,
        Guid storeId,
        string rvmSerial,
        ServiceCaseStatus status,
        string description,
        Guid openedByUserId,
        Guid? assignedToUserId,
        string? tomraTicketId,
        string? reason,
        DateTimeOffset openedAt,
        DateTimeOffset? closedAt,
        byte[]? rowVersion) => new()
        {
            Id = id,
            StoreId = storeId,
            RvmSerial = rvmSerial,
            Status = status,
            Description = description,
            OpenedByUserId = openedByUserId,
            AssignedToUserId = assignedToUserId,
            TomraTicketId = tomraTicketId,
            Reason = reason,
            OpenedAt = openedAt,
            ClosedAt = closedAt,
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
    /// Stamp the Tomra ticket id returned by the DIS adapter after case
    /// creation succeeds. Must only be called when the case is still in
    /// <see cref="ServiceCaseStatus.Open"/> and no ticket has been recorded
    /// previously — defends against duplicate DIS round-trips.
    /// </summary>
    public void AttachTomraTicket(string tomraTicketId)
    {
        if (string.IsNullOrWhiteSpace(tomraTicketId))
            throw new ArgumentException("Tomra ticket id required", nameof(tomraTicketId));
        if (TomraTicketId is not null)
            throw new InvalidOperationException("Tomra ticket id already attached");

        TomraTicketId = tomraTicketId.Trim();
    }

    /// <summary>
    /// A DRS field tech / TSG has picked up the case and started work.
    /// </summary>
    public void MarkInProgress(Guid assignedUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        if (assignedUserId == Guid.Empty) throw new ArgumentException("Assignee required", nameof(assignedUserId));
        EnsureStatus(ServiceCaseStatus.Open, "mark-in-progress");

        AssignedToUserId = assignedUserId;
        if (!string.IsNullOrWhiteSpace(reason)) Reason = reason;
        Transition(ServiceCaseStatus.InProgress, reason, assignedUserId, actorRole, occurredAtUtc);
    }

    /// <summary>
    /// Escalate to DRS TSG (out-of-SLA, repeat fault, safety issue). Legal from
    /// <see cref="ServiceCaseStatus.Open"/> or <see cref="ServiceCaseStatus.InProgress"/>.
    /// </summary>
    public void Escalate(Guid actorUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(
            new[] { ServiceCaseStatus.Open, ServiceCaseStatus.InProgress },
            "escalate");

        if (!string.IsNullOrWhiteSpace(reason)) Reason = reason;
        Transition(ServiceCaseStatus.Escalated, reason, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>
    /// Technician declares the case resolved — awaits customer confirmation to
    /// reach <see cref="ServiceCaseStatus.Closed"/>.
    /// </summary>
    public void Resolve(Guid actorUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(
            new[] { ServiceCaseStatus.InProgress, ServiceCaseStatus.Escalated },
            "resolve");

        if (!string.IsNullOrWhiteSpace(reason)) Reason = reason;
        Transition(ServiceCaseStatus.Resolved, reason, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>
    /// Customer (store operator) confirms resolution — terminal close.
    /// </summary>
    public void CloseByCustomer(Guid actorUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureStatus(ServiceCaseStatus.Resolved, "close-by-customer");

        if (!string.IsNullOrWhiteSpace(reason)) Reason = reason;
        ClosedAt = occurredAtUtc;
        Transition(ServiceCaseStatus.Closed, reason, actorUserId, actorRole, occurredAtUtc);
    }

    /// <summary>
    /// Auto-close timer fired — no customer response within the SLA window.
    /// Distinct from <see cref="CloseByCustomer"/> for audit purposes: the
    /// actor is the system, the reason encodes the timer source.
    /// </summary>
    public void AutoClose(string reason, DateTimeOffset occurredAtUtc)
    {
        EnsureStatus(ServiceCaseStatus.Resolved, "auto-close");
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Auto-close reason required", nameof(reason));

        Reason = reason;
        ClosedAt = occurredAtUtc;
        Transition(ServiceCaseStatus.Closed, reason, actorUserId: null, actorRole: "system", occurredAtUtc);
    }

    /// <summary>
    /// Withdraw a case before any substantive work has happened. Legal from
    /// any non-terminal state; terminal once executed.
    /// </summary>
    public void Cancel(Guid actorUserId, string? actorRole, string? reason, DateTimeOffset occurredAtUtc)
    {
        EnsureOneOf(
            new[]
            {
                ServiceCaseStatus.Open,
                ServiceCaseStatus.InProgress,
                ServiceCaseStatus.Escalated,
                ServiceCaseStatus.Resolved,
            },
            "cancel");

        if (!string.IsNullOrWhiteSpace(reason)) Reason = reason;
        ClosedAt = occurredAtUtc;
        Transition(ServiceCaseStatus.Cancelled, reason, actorUserId, actorRole, occurredAtUtc);
    }

    // ------------------------------------------------------------------
    //  Internals
    // ------------------------------------------------------------------

    private void Transition(
        ServiceCaseStatus next,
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
        ServiceCaseStatus previous,
        ServiceCaseStatus next,
        DateTimeOffset occurredAtUtc,
        string? reason,
        Guid? actorUserId,
        string? actorRole)
    {
        _domainEvents.Add(new ServiceCaseStateChangedEvent(
            CaseId: Id,
            StoreId: StoreId,
            RvmSerial: RvmSerial,
            PreviousStatus: previous,
            NewStatus: next,
            TomraTicketId: TomraTicketId,
            Reason: reason,
            ActorUserId: actorUserId,
            ActorRole: actorRole,
            OccurredAt: occurredAtUtc));
    }

    private void EnsureStatus(ServiceCaseStatus required, string operation)
    {
        if (Status != required)
        {
            throw new ServiceCaseStateException(
                code: $"servicecase_invalid_transition_{operation}",
                message: $"Cannot {operation} a service case in status {Status}; expected {required}");
        }
    }

    private void EnsureOneOf(IReadOnlyCollection<ServiceCaseStatus> allowed, string operation)
    {
        if (!allowed.Contains(Status))
        {
            var allowedList = string.Join(",", allowed);
            throw new ServiceCaseStateException(
                code: $"servicecase_invalid_transition_{operation}",
                message: $"Cannot {operation} a service case in status {Status}; expected one of [{allowedList}]");
        }
    }
}
