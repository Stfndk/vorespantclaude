namespace Vorespant.Application.Kpi.Dtos;

/// <summary>
/// Per-store KPI payload for SCR-040 / SCR-041 (Købmand dashboard). Contains
/// the window totals, the current day, and a per-day series for the sparklines.
/// </summary>
/// <param name="StoreId">Store id the KPIs cover.</param>
/// <param name="StoreName">Display label.</param>
/// <param name="From">Inclusive start of the window (UTC date).</param>
/// <param name="To">Inclusive end of the window (UTC date).</param>
/// <param name="Totals">Sum across the window.</param>
/// <param name="Today">The last day in the window, broken out for the hero tiles.</param>
/// <param name="DailySeries">One entry per calendar day in <c>[From,To]</c>; missing days are zero.</param>
public sealed record StoreKpisDto(
    Guid StoreId,
    string StoreName,
    DateOnly From,
    DateOnly To,
    KpiMetrics Totals,
    KpiMetrics Today,
    IReadOnlyList<KpiDailyPoint> DailySeries);

/// <summary>A single point on the daily sparkline.</summary>
/// <param name="Date">The day.</param>
/// <param name="Metrics">Zero-filled when no snapshot exists for that day.</param>
public sealed record KpiDailyPoint(DateOnly Date, KpiMetrics Metrics);
