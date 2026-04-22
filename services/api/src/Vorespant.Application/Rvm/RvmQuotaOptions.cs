namespace Vorespant.Application.Rvm;

/// <summary>
/// Strongly-typed options for the GAP-003 RVM reset quota. Bound from the
/// <c>Rvm:Quota</c> configuration section during DI registration.
/// </summary>
public sealed class RvmQuotaOptions
{
    /// <summary>Daily reset cap per RVM (Europe/Copenhagen day).</summary>
    public int DailyResetsPerRvm { get; set; } = 3;
}
