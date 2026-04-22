using Vorespant.Common;

namespace Vorespant.Domain.Approvals;

/// <summary>
/// The state an <see cref="ApprovalRequest"/> can be in. The aggregate enforces
/// all transitions — callers cannot flip the flag directly.
/// </summary>
public enum ApprovalStatus
{
    /// <summary>Awaiting a købmand-level decision (or higher).</summary>
    Pending,
    /// <summary>Approved; the originating domain may proceed.</summary>
    Approved,
    /// <summary>Rejected; the originating domain should surface the reason to the raiser.</summary>
    Rejected,
    /// <summary>Withdrawn by the raiser before a decision was made.</summary>
    Withdrawn,
}

/// <summary>
/// GAP-001 ±10% deposit-deviation approvals are the canonical use case, but
/// the aggregate is generic: any domain that needs a "købmand OKs this before
/// we proceed" step can raise an <see cref="ApprovalRequest"/>.
/// </summary>
/// <remarks>
/// <para>
/// The aggregate owns its state machine. <see cref="Pending"/> is the only
/// writable state; any transition out of pending emits an
/// <see cref="ApprovalDecidedEvent"/> that callers must drain onto the outbox
/// inside the same SQL transaction that persists the update.
/// </para>
/// <para>
/// Writers supply the caller's user id. Authorisation (købmand-or-above, store
/// access) is enforced at the application boundary — the aggregate only
/// guards transitions, not identity.
/// </para>
/// </remarks>
public sealed class ApprovalRequest
{
    private readonly List<ApprovalDecidedEvent> _events = new();

    /// <summary>Surrogate identifier, set once on Raise.</summary>
    public Guid Id { get; private set; }

    /// <summary>Store the approval is scoped to. Never null.</summary>
    public string StoreId { get; private set; } = null!;

    /// <summary>The subject domain requiring approval, e.g. "visit" / "pickup" / "deposit-deviation".</summary>
    public string Subject { get; private set; } = null!;

    /// <summary>Machine-readable reason token — renders into UI copy on both client platforms.</summary>
    public string Reason { get; private set; } = null!;

    /// <summary>Free-form detail the raiser attached (e.g. observed vs expected volume).</summary>
    public string? Detail { get; private set; }

    /// <summary>Current status.</summary>
    public ApprovalStatus Status { get; private set; } = ApprovalStatus.Pending;

    /// <summary>Who raised the request — always a user id.</summary>
    public string RaisedByUserId { get; private set; } = null!;

    /// <summary>Decision actor, set once the aggregate leaves <see cref="ApprovalStatus.Pending"/>.</summary>
    public string? DecidedByUserId { get; private set; }

    /// <summary>Decision timestamp, set on Approve/Reject/Withdraw.</summary>
    public DateTimeOffset? DecidedUtc { get; private set; }

    /// <summary>Free-form decision note the decider attached (rejection reason, approver comment).</summary>
    public string? DecisionNote { get; private set; }

    /// <summary>When the request was first raised.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Optimistic-concurrency token. Writers re-read and retry on mismatch.</summary>
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    /// <summary>Domain events pending outbox publication. Drained by the application handler after commit.</summary>
    public IReadOnlyList<ApprovalDecidedEvent> DrainEvents()
    {
        var snapshot = _events.ToArray();
        _events.Clear();
        return snapshot;
    }

    private ApprovalRequest() { }

    /// <summary>Factory: raise a new pending approval request.</summary>
    public static ApprovalRequest Raise(
        string storeId,
        string subject,
        string reason,
        string? detail,
        string raisedByUserId,
        IClock clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(raisedByUserId);
        ArgumentNullException.ThrowIfNull(clock);

        return new ApprovalRequest
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            Subject = subject,
            Reason = reason,
            Detail = detail,
            Status = ApprovalStatus.Pending,
            RaisedByUserId = raisedByUserId,
            CreatedUtc = clock.UtcNow,
        };
    }

    /// <summary>Approve a pending request. Throws <see cref="ApprovalStateException"/> from any other state.</summary>
    public void Approve(string decidedByUserId, string? note, IClock clock)
    {
        Transition(ApprovalStatus.Approved, decidedByUserId, note, clock);
    }

    /// <summary>Reject a pending request. Throws <see cref="ApprovalStateException"/> from any other state.</summary>
    public void Reject(string decidedByUserId, string? note, IClock clock)
    {
        Transition(ApprovalStatus.Rejected, decidedByUserId, note, clock);
    }

    /// <summary>
    /// Withdraw a pending request — only the original raiser may do so.
    /// Application handlers enforce the identity match before calling.
    /// </summary>
    public void Withdraw(string decidedByUserId, string? note, IClock clock)
    {
        Transition(ApprovalStatus.Withdrawn, decidedByUserId, note, clock);
    }

    private void Transition(ApprovalStatus target, string decidedByUserId, string? note, IClock clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decidedByUserId);
        ArgumentNullException.ThrowIfNull(clock);

        if (Status != ApprovalStatus.Pending)
        {
            throw new ApprovalStateException(
                $"approval_invalid_transition_{target.ToString().ToLowerInvariant()}",
                $"Approval {Id} is {Status} and cannot transition to {target}.");
        }

        Status = target;
        DecidedByUserId = decidedByUserId;
        DecidedUtc = clock.UtcNow;
        DecisionNote = note;
        _events.Add(new ApprovalDecidedEvent(Id, StoreId, Subject, target, decidedByUserId, DecidedUtc.Value));
    }
}

/// <summary>
/// Raised each time an <see cref="ApprovalRequest"/> leaves the pending state.
/// Consumers: the originating domain (visits, pickups) listen for their
/// subject + decision pair; the notifications worker fans it out to the
/// raiser's inbox.
/// </summary>
public sealed record ApprovalDecidedEvent(
    Guid ApprovalId,
    string StoreId,
    string Subject,
    ApprovalStatus Decision,
    string DecidedByUserId,
    DateTimeOffset DecidedUtc);

/// <summary>
/// Thrown when the aggregate is asked to transition from a non-pending state.
/// The global exception middleware maps this to 409 Conflict with the
/// error code surfaced in <c>type</c>.
/// </summary>
public sealed class ApprovalStateException : Exception
{
    public string Code { get; }
    public ApprovalStateException(string code, string message) : base(message) => Code = code;
}
