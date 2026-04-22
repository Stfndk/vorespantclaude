using Microsoft.Extensions.Logging;

namespace Vorespant.Jobs.Jobs;

/// <summary>
/// Pre-aggregates KPI rollups (accepted/rejected by store/day) into <c>vp.KpiDaily</c>.
/// Stubbed — will run a window function over the visits table once the schema is in place.
/// </summary>
internal sealed class KpiAggregateJob : IJob
{
    private readonly ILogger<KpiAggregateJob> _logger;
    public KpiAggregateJob(ILogger<KpiAggregateJob> logger) => _logger = logger;

    public string Name => "kpi-aggregate";

    public Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("[stub] Would run KPI aggregate window queries for yesterday's visits");
        return Task.CompletedTask;
    }
}
