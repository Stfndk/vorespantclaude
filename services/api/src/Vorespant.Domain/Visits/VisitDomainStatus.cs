namespace Vorespant.Domain.Visits;

/// <summary>
/// The full pickup-visit state machine — a conceptual state that overlays
/// the persisted <c>vp.Visit.Status</c> and <c>vp.Visit.ApprovalStatus</c>
/// columns. Mapping to the persistence layer is performed by
/// <c>VisitPersistenceMapper</c> in the Application layer.
/// </summary>
/// <remarks>
/// <para>
/// The flow implements GAP-002 — a visit created &gt;48h in advance on a day
/// with remaining capacity is auto-approved; everything else lands in
/// PendingApproval for DRS staff to triage. Once approved (manually or
/// automatically) the visit enters the lifecycle proper and transitions
/// through the driver-facing statuses.
/// </para>
/// <para>
/// State transitions permitted:
/// <code>
///   (new)           → Requested
///   Requested       → AutoApproved | PendingApproval
///   PendingApproval → AutoApproved (rare — retro approval) | Cancelled
///   AutoApproved    → Scheduled (on dispatcher assigning a driver) | Cancelled
///   Scheduled       → Completed | Cancelled
///   Completed       → (terminal)
///   Cancelled       → (terminal)
/// </code>
/// </para>
/// </remarks>
public enum VisitDomainStatus
{
    /// <summary>Default zero value — never persisted. Indicates an unresolved state.</summary>
    Unknown = 0,

    /// <summary>Just created; auto-approve rule hasn't run yet. Transient in-memory state.</summary>
    Requested,

    /// <summary>Cleared the auto-approve rule (≥48h notice + capacity available).</summary>
    AutoApproved,

    /// <summary>Failed the auto-approve rule (too close in time or store at capacity). Awaits DRS staff.</summary>
    PendingApproval,

    /// <summary>Approved and handed to the dispatcher — a driver + window are now assigned.</summary>
    Scheduled,

    /// <summary>Pickup actually happened; terminal state.</summary>
    Completed,

    /// <summary>Cancelled by the store or by DRS; terminal state.</summary>
    Cancelled,
}
