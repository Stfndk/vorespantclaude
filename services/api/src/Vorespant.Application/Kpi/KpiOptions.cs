namespace Vorespant.Application.Kpi;

/// <summary>
/// Options section <c>Kpi</c> in appsettings. Cache TTL for hot KPI queries
/// (target hit ratio ≥ 60%) and the maximum concurrent PDF renderings
/// (bounded to protect the ACA container's CPU budget).
/// </summary>
public sealed class KpiOptions
{
    /// <summary>Config section name.</summary>
    public const string SectionName = "Kpi";

    /// <summary>Cache TTL for store + region KPI responses. Default 10 minutes.</summary>
    public TimeSpan CacheTtl { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Maximum rows a single report may contain — 50 stores × 31 days × 10 metrics.</summary>
    public int MaxReportRows { get; set; } = 50 * 31;

    /// <summary>Maximum concurrent PDF renderings. Default 2 — QuestPDF is CPU-heavy.</summary>
    public int MaxConcurrentPdf { get; set; } = 2;

    /// <summary>Largest window (days) a single query may span. Default 366.</summary>
    public int MaxWindowDays { get; set; } = 366;
}
