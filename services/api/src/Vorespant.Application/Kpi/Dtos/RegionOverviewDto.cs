namespace Vorespant.Application.Kpi.Dtos;

/// <summary>
/// Region-level aggregate for SCR-070 (Distriktchef overview). Contains the
/// rolled-up totals plus a one-row breakdown per store so the frontend can
/// render the per-store table without another round-trip.
/// </summary>
/// <param name="RegionId">Logical region id the caller requested.</param>
/// <param name="From">Inclusive start.</param>
/// <param name="To">Inclusive end.</param>
/// <param name="StoreCount">Stores included in the totals.</param>
/// <param name="Totals">Summed metrics across every store in the region.</param>
/// <param name="Stores">Per-store breakdown — one row per accessible store.</param>
public sealed record RegionOverviewDto(
    string RegionId,
    DateOnly From,
    DateOnly To,
    int StoreCount,
    KpiMetrics Totals,
    IReadOnlyList<StoreBreakdown> Stores);

/// <summary>One row in a region's per-store breakdown.</summary>
/// <param name="StoreId">Store id.</param>
/// <param name="StoreName">Display label.</param>
/// <param name="Totals">Summed metrics for this store across the window.</param>
public sealed record StoreBreakdown(
    Guid StoreId,
    string StoreName,
    KpiMetrics Totals);
