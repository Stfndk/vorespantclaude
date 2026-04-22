namespace Vorespant.Jobs;

/// <summary>
/// Strongly-typed configuration for the jobs dispatcher. Bound from the
/// <c>Jobs</c> section of configuration at startup, e.g.
/// <code>
/// {
///   "Jobs": {
///     "DefaultTimeoutSeconds": 1800,
///     "Overrides": {
///       "master-data-sync": { "TimeoutSeconds": 2700 },
///       "kpi-aggregate":    { "TimeoutSeconds": 900 }
///     }
///   }
/// }
/// </code>
/// </summary>
/// <remarks>
/// <para>
/// The default timeout matches ACA Jobs' per-invocation wall-clock budget on the
/// Consumption plan (one hour hard limit — we land at 30 minutes to leave head-room
/// for retries). Individual jobs can lengthen or tighten their budget via the
/// <see cref="Overrides"/> map; the override is looked up by <see cref="IJob.Name"/>
/// using case-insensitive comparison.
/// </para>
/// <para>
/// When a job exceeds its timeout the dispatcher cancels the <see cref="CancellationToken"/>
/// passed into <see cref="IJob.RunAsync"/>. The job contract is to observe the token and
/// surface <see cref="OperationCanceledException"/> — the dispatcher then records a
/// <c>timeout</c> outcome and exits non-zero so ACA Jobs retries per the backoff policy.
/// </para>
/// </remarks>
public sealed class JobOptions
{
    /// <summary>Configuration section name — bind with <c>Configure&lt;JobOptions&gt;(config.GetSection("Jobs"))</c>.</summary>
    public const string SectionName = "Jobs";

    /// <summary>Timeout applied when a job has no entry in <see cref="Overrides"/>. Default: 1800 s (30 min).</summary>
    public int DefaultTimeoutSeconds { get; set; } = 1800;

    /// <summary>
    /// Per-job overrides keyed by <see cref="IJob.Name"/>. Keys are compared case-insensitively
    /// — callers should still use the exact lowercase name for readability.
    /// </summary>
    public Dictionary<string, JobOverride> Overrides { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the timeout for a given job, falling back to <see cref="DefaultTimeoutSeconds"/>.
    /// A non-positive override collapses to the default — that protects against a typo in
    /// configuration accidentally disabling the timeout entirely.
    /// </summary>
    public TimeSpan ResolveTimeout(string jobName)
    {
        if (Overrides.TryGetValue(jobName, out var over) && over?.TimeoutSeconds is int s && s > 0)
        {
            return TimeSpan.FromSeconds(s);
        }
        return TimeSpan.FromSeconds(Math.Max(1, DefaultTimeoutSeconds));
    }
}

/// <summary>
/// Per-job override. Only fields that deviate from the defaults need to be set.
/// </summary>
public sealed class JobOverride
{
    /// <summary>Overrides <see cref="JobOptions.DefaultTimeoutSeconds"/> for this job.</summary>
    public int? TimeoutSeconds { get; set; }
}
