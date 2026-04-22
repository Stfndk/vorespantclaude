using Microsoft.Extensions.Logging;

namespace Vorespant.Jobs.Jobs;

/// <summary>
/// GDPR retention sweep — deletes/anonymises personal data older than the retention window.
/// Stubbed for now; the actual DELETE statements land with the full schema.
/// </summary>
internal sealed class RetentionSweepJob : IJob
{
    private readonly ILogger<RetentionSweepJob> _logger;
    public RetentionSweepJob(ILogger<RetentionSweepJob> logger) => _logger = logger;

    public string Name => "retention-sweep";

    public Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("[stub] Would delete/anonymise personal data beyond retention window");
        return Task.CompletedTask;
    }
}
