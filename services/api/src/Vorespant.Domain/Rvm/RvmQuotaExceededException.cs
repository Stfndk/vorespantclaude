namespace Vorespant.Domain.Rvm;

/// <summary>
/// Thrown when a caller attempts a reset against an RVM that has already
/// consumed its GAP-003 daily quota (3 resets per RVM per Europe/Copenhagen
/// day). The global exception middleware maps this to HTTP 429 Too Many
/// Requests with <see cref="ErrorCode"/> surfaced in the <c>type</c> field.
/// </summary>
/// <remarks>
/// <para>
/// The quota is enforced inside a single SQL round-trip using an atomic
/// UPSERT against <c>rvm.ResetQuota</c> with a <c>WHERE counter &lt; @cap</c>
/// guard. Zero rows affected = quota already exhausted = this exception. No
/// race condition is possible because the check and the increment are the
/// same statement.
/// </para>
/// <para>
/// The caller-facing remedy is explicit in the <see cref="Message"/>:
/// "open a service case instead." The mobile app surfaces this copy verbatim
/// on the reset screen — keep the wording stable.
/// </para>
/// </remarks>
public sealed class RvmQuotaExceededException : Exception
{
    /// <summary>The stable error code the middleware surfaces in ProblemDetails <c>type</c>.</summary>
    public const string ErrorCode = "rvm_quota_exceeded";

    /// <summary>The RVM serial that ran out of quota.</summary>
    public string RvmSerial { get; }

    /// <summary>How many resets the RVM already used today.</summary>
    public int UsedResets { get; }

    /// <summary>The configured cap (from <c>Rvm:Quota:DailyResetsPerRvm</c>).</summary>
    public int DailyCap { get; }

    public RvmQuotaExceededException(string rvmSerial, int usedResets, int dailyCap)
        : base(
            $"RVM {rvmSerial} has already used its daily reset quota " +
            $"({usedResets}/{dailyCap}). Open a service case instead.")
    {
        RvmSerial = rvmSerial;
        UsedResets = usedResets;
        DailyCap = dailyCap;
    }
}
