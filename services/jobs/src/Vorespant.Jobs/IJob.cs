namespace Vorespant.Jobs;

/// <summary>
/// Contract for a one-shot scheduled job. Each ACA Job container invokes a single <see cref="IJob"/>
/// by name; the <c>JOB_NAME</c> env var selects which one runs in this container invocation.
/// </summary>
public interface IJob
{
    /// <summary>Stable identifier used by <c>JOB_NAME</c> to select this job.</summary>
    string Name { get; }

    /// <summary>Run the job. Must be idempotent — ACA Jobs retry on failure.</summary>
    Task RunAsync(CancellationToken ct);
}
