using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Common;

namespace Vorespant.Jobs;

/// <summary>
/// Dispatches a single job run: resolves the <see cref="IJob"/> by name, seeds
/// a correlation context so every log line carries <c>{Job, JobRunId}</c>,
/// enforces the configured timeout, and records exactly one metric observation
/// per run.
/// </summary>
/// <remarks>
/// <para>
/// Extracted from <c>Program.cs</c> so the dispatch logic is unit-testable without
/// bringing up the whole Generic Host. The runner owns no state of its own —
/// everything it needs is injected via constructor parameters.
/// </para>
/// <para>
/// The runner never rethrows: it always returns an integer exit code that the
/// entry point passes straight to <see cref="Environment.Exit(int)"/>. That
/// keeps the exit-code contract (<c>0</c>=success, <c>1</c>=failure, <c>2</c>=bad JOB_NAME)
/// in one place.
/// </para>
/// </remarks>
public sealed class JobRunner
{
    /// <summary>Exit code when the job ran to completion without throwing.</summary>
    public const int ExitSuccess = 0;

    /// <summary>Exit code when the job threw or timed out — ACA Jobs will retry per the backoff policy.</summary>
    public const int ExitFailure = 1;

    /// <summary>Exit code when <c>JOB_NAME</c> was blank or unknown — this is a misconfiguration, not a retryable runtime failure.</summary>
    public const int ExitBadJobName = 2;

    private readonly IEnumerable<IJob> _jobs;
    private readonly ICorrelationAccessor _correlation;
    private readonly JobMetrics _metrics;
    private readonly JobOptions _options;
    private readonly ILogger<JobRunner> _logger;

    /// <summary>Creates a new runner. Register once as a singleton alongside the <see cref="IJob"/> collection.</summary>
    public JobRunner(
        IEnumerable<IJob> jobs,
        ICorrelationAccessor correlation,
        JobMetrics metrics,
        IOptions<JobOptions> options,
        ILogger<JobRunner> logger)
    {
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Resolves the job matching <paramref name="jobName"/> (case-insensitive) and executes it
    /// under the configured timeout + metric + correlation wrapper.
    /// </summary>
    /// <param name="jobName">The <c>JOB_NAME</c> env var value injected by ACA Jobs.</param>
    /// <param name="hostToken">The host's application-stopping token. Linked with the timeout so <c>SIGTERM</c> aborts cleanly.</param>
    /// <returns>An exit code suitable for passing straight to <see cref="Environment.Exit(int)"/>.</returns>
    public async Task<int> RunAsync(string? jobName, CancellationToken hostToken)
    {
        if (string.IsNullOrWhiteSpace(jobName))
        {
            _logger.LogError(
                "JOB_NAME environment variable is not set. Available jobs: {Jobs}",
                string.Join(", ", _jobs.Select(j => j.Name)));
            return ExitBadJobName;
        }

        var job = _jobs.FirstOrDefault(j => string.Equals(j.Name, jobName, StringComparison.OrdinalIgnoreCase));
        if (job is null)
        {
            _logger.LogError(
                "Unknown JOB_NAME={JobName}. Available jobs: {Jobs}",
                jobName, string.Join(", ", _jobs.Select(j => j.Name)));
            return ExitBadJobName;
        }

        var runId = Guid.NewGuid().ToString("N");
        _correlation.SetContext(new CorrelationContext
        {
            CorrelationId = $"job-{job.Name}-{runId}",
            Persona = "system-job",
            Version = Environment.GetEnvironmentVariable("GIT_SHA") ?? "local",
        });

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["Job"] = job.Name,
            ["JobRunId"] = runId,
        });

        var timeout = _options.ResolveTimeout(job.Name);
        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(hostToken, timeoutCts.Token);

        var stopwatch = Stopwatch.StartNew();
        _logger.LogInformation(
            "Job starting. Name={JobName} RunId={JobRunId} TimeoutSeconds={TimeoutSeconds}",
            job.Name, runId, (int)timeout.TotalSeconds);

        try
        {
            await job.RunAsync(linked.Token).ConfigureAwait(false);
            stopwatch.Stop();
            _metrics.RecordRun(job.Name, JobMetrics.OutcomeSuccess, stopwatch.Elapsed.TotalMilliseconds);
            _logger.LogInformation(
                "Job completed. Name={JobName} RunId={JobRunId} DurationMs={DurationMs}",
                job.Name, runId, (long)stopwatch.Elapsed.TotalMilliseconds);
            return ExitSuccess;
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
        {
            stopwatch.Stop();
            _metrics.RecordRun(job.Name, JobMetrics.OutcomeTimeout, stopwatch.Elapsed.TotalMilliseconds);
            _logger.LogError(
                "Job timed out after {TimeoutSeconds}s. Name={JobName} RunId={JobRunId} DurationMs={DurationMs}",
                (int)timeout.TotalSeconds, job.Name, runId, (long)stopwatch.Elapsed.TotalMilliseconds);
            return ExitFailure;
        }
        catch (OperationCanceledException) when (hostToken.IsCancellationRequested)
        {
            // SIGTERM / host shutdown — not a retryable failure, but ACA Jobs records it as
            // such anyway. We tag it as timeout for metrics so the alert doesn't scream.
            stopwatch.Stop();
            _metrics.RecordRun(job.Name, JobMetrics.OutcomeTimeout, stopwatch.Elapsed.TotalMilliseconds);
            _logger.LogWarning(
                "Job aborted by host shutdown. Name={JobName} RunId={JobRunId} DurationMs={DurationMs}",
                job.Name, runId, (long)stopwatch.Elapsed.TotalMilliseconds);
            return ExitFailure;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _metrics.RecordRun(job.Name, JobMetrics.OutcomeFailure, stopwatch.Elapsed.TotalMilliseconds);
            _logger.LogError(
                ex,
                "Job failed. Name={JobName} RunId={JobRunId} DurationMs={DurationMs}",
                job.Name, runId, (long)stopwatch.Elapsed.TotalMilliseconds);
            return ExitFailure;
        }
    }
}
