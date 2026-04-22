using Microsoft.Extensions.Logging;

namespace Vorespant.Jobs.Jobs;

/// <summary>
/// Nightly sync of master data (chains, stores, SKUs) from DIS/Navision into the local cache.
/// STUBBED: in dev mode the DIS adapter is returning in-memory sample data, so we just log
/// that the sync would run. Replace with HttpClient calls to dis-adapter when GAP-005 is resolved.
/// </summary>
internal sealed class MasterDataSyncJob : IJob
{
    private readonly ILogger<MasterDataSyncJob> _logger;
    public MasterDataSyncJob(ILogger<MasterDataSyncJob> logger) => _logger = logger;

    public string Name => "master-data-sync";

    public Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("[stub] Would fetch /navision/chains + /navision/stores + /navision/skus and upsert into SQL");
        return Task.CompletedTask;
    }
}
