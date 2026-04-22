namespace Vorespant.Domain.Rvm;

/// <summary>
/// Severity classification for an RVM alarm raised by a Tomra reverse-vending
/// machine. Mirrors the Tomra DIS severity field so we can pass the original
/// value through without translation.
/// </summary>
/// <remarks>
/// The machine-layer vocabulary is "priority" (P1/P2/P3); we keep the same
/// word at the domain layer so operators reading logs and the DIS docs see
/// the same codes.
/// </remarks>
public enum RvmAlarmSeverity
{
    /// <summary>Unrecognised severity — treated conservatively as P2 for routing.</summary>
    Unknown = 0,

    /// <summary>P1 — machine out of service; blocks consumer returns. Needs a reset or service call within the hour.</summary>
    P1 = 1,

    /// <summary>P2 — degraded operation (paper low, vision dirty, etc.). Needs attention today.</summary>
    P2 = 2,

    /// <summary>P3 — informational (scheduled maintenance, firmware nudge). No SLA.</summary>
    P3 = 3,
}
