using System.Diagnostics.Metrics;

namespace Vorespant.Jobs;

/// <summary>
/// OpenTelemetry <see cref="Meter"/> + instruments for the scheduled-jobs container.
/// Exposes the <c>jobs_runs_total</c> counter and <c>jobs_duration_ms</c> histogram
/// that dashboards + alerts read.
/// </summary>
/// <remarks>
/// <para>
/// The meter name is <c>Vorespant.Jobs</c> — must match the <c>AddMeter</c> call wired up
/// in <see cref="Program"/> alongside the Azure Monitor OTel exporter. If that wiring is
/// missed, the instruments still work in-process but never reach App Insights, so the
/// job-failure alert silently stops firing. The value is also exported as
/// <see cref="MeterName"/> for the alert-rule KQL queries.
/// </para>
/// <para>
/// Every completed job run — success, failure, or timeout — is recorded exactly once by
/// the <see cref="JobRunner"/>. Tags are <c>job</c> (stable <see cref="IJob.Name"/>) and
/// <c>outcome</c> (<c>success</c> | <c>failure</c> | <c>timeout</c>). Cardinality stays
/// low: four job names × three outcomes = twelve series.
/// </para>
/// </remarks>
public sealed class JobMetrics : IDisposable
{
    /// <summary>Meter name — must be added to the OTel <c>AddMeter</c> wiring.</summary>
    public const string MeterName = "Vorespant.Jobs";

    /// <summary>Outcome tag when a job returned normally.</summary>
    public const string OutcomeSuccess = "success";

    /// <summary>Outcome tag when a job threw (and it was not the dispatcher's own cancellation).</summary>
    public const string OutcomeFailure = "failure";

    /// <summary>Outcome tag when the dispatcher cancelled the job because it exceeded its configured timeout.</summary>
    public const string OutcomeTimeout = "timeout";

    private readonly Meter _meter;
    private readonly Counter<long> _runsTotal;
    private readonly Histogram<double> _duration;

    /// <summary>
    /// Constructs the meter and all instruments. Singleton lifetime — a second
    /// instantiation would create a duplicate meter and the exporter would double-count.
    /// </summary>
    public JobMetrics()
    {
        _meter = new Meter(MeterName, "1.0.0");

        _runsTotal = _meter.CreateCounter<long>(
            name: "jobs_runs_total",
            unit: "{runs}",
            description: "Count of job runs, tagged with job name + outcome.");

        _duration = _meter.CreateHistogram<double>(
            name: "jobs_duration_ms",
            unit: "ms",
            description: "Wall-clock duration of job runs, tagged with job name + outcome.");
    }

    /// <summary>
    /// Records a completed job run.
    /// </summary>
    /// <param name="jobName">Stable <see cref="IJob.Name"/> — used as the <c>job</c> tag.</param>
    /// <param name="outcome">One of <see cref="OutcomeSuccess"/>, <see cref="OutcomeFailure"/>, <see cref="OutcomeTimeout"/>.</param>
    /// <param name="durationMs">Wall-clock duration in milliseconds.</param>
    public void RecordRun(string jobName, string outcome, double durationMs)
    {
        var tags = new KeyValuePair<string, object?>[]
        {
            new("job", jobName),
            new("outcome", outcome),
        };
        _runsTotal.Add(1, tags);
        _duration.Record(durationMs, tags);
    }

    /// <inheritdoc />
    public void Dispose() => _meter.Dispose();
}
