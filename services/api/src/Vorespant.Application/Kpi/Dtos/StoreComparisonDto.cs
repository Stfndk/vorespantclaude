namespace Vorespant.Application.Kpi.Dtos;

/// <summary>
/// Side-by-side comparison of N stores on a single day (SCR-071).
/// Each row is one store's latest snapshot on or before <see cref="On"/>.
/// </summary>
/// <param name="On">The day the comparison is against.</param>
/// <param name="Stores">Per-store metrics.</param>
public sealed record StoreComparisonDto(
    DateOnly On,
    IReadOnlyList<StoreBreakdown> Stores);
