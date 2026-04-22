namespace Vorespant.Dis.Application.Facades;

/// <summary>
/// Facade over Navision master-data (chains, stores, SKUs).
/// Real DIS schema unknown until DRS publishes it (GAP-005) — until then,
/// this port is backed by an in-memory stub in <c>Vorespant.Dis.Api.Stubs</c>.
/// </summary>
public interface INavisionFacade
{
    Task<IReadOnlyList<Chain>> GetChainsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Store>> GetStoresForChainAsync(string chainId, CancellationToken ct = default);
    Task<Store?> GetStoreAsync(string storeId, CancellationToken ct = default);
    Task<IReadOnlyList<Sku>> GetSkusAsync(CancellationToken ct = default);
}

public sealed record Chain(string Id, string Name, string HeadOfficeCity, int StoreCount);
public sealed record Store(string Id, string ChainId, string Name, string City, string PostalCode, string Address, double Lat, double Lng, string OpeningHoursSummary);
public sealed record Sku(string Id, string Description, string PackagingType, decimal DepositAmount, string Barcode);
