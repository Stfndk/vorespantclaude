using Vorespant.Dis.Api.Stubs;
using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Facades.Navision;

/// <summary>
/// Stub implementation of <see cref="INavisionFacade"/>. Returns canned sample data from <see cref="SampleData"/>.
/// Active while <c>DIS_BASE_URL</c> is empty (see <c>DependencyInjection.cs</c>).
/// When DRS publishes the DIS contract (GAP-005), replace this with a real HTTP client.
/// </summary>
internal sealed class NavisionStubFacade : INavisionFacade
{
    public Task<IReadOnlyList<Chain>> GetChainsAsync(CancellationToken ct = default)
        => Task.FromResult(SampleData.Chains);

    public Task<IReadOnlyList<Store>> GetStoresForChainAsync(string chainId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Store>>(SampleData.Stores.Where(s => s.ChainId == chainId).ToArray());

    public Task<Store?> GetStoreAsync(string storeId, CancellationToken ct = default)
        => Task.FromResult(SampleData.Stores.FirstOrDefault(s => s.Id == storeId));

    public Task<IReadOnlyList<Sku>> GetSkusAsync(CancellationToken ct = default)
        => Task.FromResult(SampleData.Skus);
}
