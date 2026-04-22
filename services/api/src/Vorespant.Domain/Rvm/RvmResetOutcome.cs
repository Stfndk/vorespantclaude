namespace Vorespant.Domain.Rvm;

/// <summary>
/// Result of a reset attempt issued against a Tomra RVM via the DIS Adapter.
/// </summary>
public enum RvmResetOutcome
{
    /// <summary>Reset request is in flight; DIS has accepted the command but the machine hasn't acknowledged yet.</summary>
    Queued = 0,

    /// <summary>Machine acknowledged the reset and the alarm cleared.</summary>
    Success = 1,

    /// <summary>DIS rejected the request or the machine failed to clear. Operator needs to open a service case.</summary>
    Failed = 2,
}
