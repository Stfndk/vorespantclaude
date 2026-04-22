using Microsoft.Extensions.Logging;

namespace Vorespant.Jobs.Jobs;

/// <summary>
/// Compares our cached master data against DIS and raises an alert when drift is detected
/// (e.g. store added in Navision but missing locally). Stubbed until the DIS client ships.
/// </summary>
internal sealed class DisDriftCheckJob : IJob
{
    private readonly ILogger<DisDriftCheckJob> _logger;
    public DisDriftCheckJob(ILogger<DisDriftCheckJob> logger) => _logger = logger;

    public string Name => "dis-drift-check";

    public Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("[stub] Would compare local cache against DIS and emit DriftDetected events");
        return Task.CompletedTask;
    }
}
