namespace Vorespant.Application.Kpi.Ports;

/// <summary>
/// Lookup port the KPI queries use to resolve a store id to a human label and
/// to enumerate the stores in a region. The backing implementation reads from
/// <c>vp.Store</c> via Dapper; tests stub it.
/// </summary>
public interface IKpiStoreDirectory
{
    /// <summary>
    /// Resolves the display label (TradingName ?? LegalName) for each store id.
    /// Missing ids are returned with a label of <c>"Unknown store"</c> so reports
    /// don't blow up on stale snapshots.
    /// </summary>
    /// <param name="storeIds">Ids to resolve.</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(
        IReadOnlyCollection<Guid> storeIds,
        CancellationToken ct);

    /// <summary>
    /// Returns the store ids belonging to the region identified by
    /// <paramref name="regionId"/>. Regions are currently modelled as
    /// postal-code prefixes on <c>vp.Store</c>; the backing query
    /// implements that mapping.
    /// </summary>
    /// <param name="regionId">Region identifier (postal-prefix or logical code).</param>
    /// <param name="ct">Cancellation.</param>
    Task<IReadOnlyList<Guid>> GetStoreIdsForRegionAsync(
        string regionId,
        CancellationToken ct);
}
