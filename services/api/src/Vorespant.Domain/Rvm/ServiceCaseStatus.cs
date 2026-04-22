namespace Vorespant.Domain.Rvm;

/// <summary>
/// Lifecycle states for a <see cref="ServiceCase"/>. The state machine is owned
/// by the aggregate; transitions always pass through <c>ServiceCase.Transition</c>
/// and raise a <see cref="ServiceCaseStateChangedEvent"/>.
/// </summary>
public enum ServiceCaseStatus
{
    /// <summary>Default sentinel for unmapped DB values.</summary>
    Unknown = 0,

    /// <summary>Freshly created by a store operator; awaits DRS triage or Tomra ticket acceptance.</summary>
    Open = 1,

    /// <summary>A field technician or TSG has picked up the case and is working it.</summary>
    InProgress = 2,

    /// <summary>Case was escalated to DRS TSG (out-of-SLA, repeat fault, safety issue).</summary>
    Escalated = 3,

    /// <summary>Resolved by the technician; awaits customer confirmation.</summary>
    Resolved = 4,

    /// <summary>Terminal — customer (or auto-close timer) confirmed resolution.</summary>
    Closed = 5,

    /// <summary>Terminal — withdrawn by the store or DRS before any work happened.</summary>
    Cancelled = 6,
}
