using Vorespant.Application.Kpi.Dtos;

namespace Vorespant.Application.Kpi.Ports;

/// <summary>
/// Renders a KPI report into one of three wire formats. Implemented in
/// infrastructure — CSV is in-memory, XLSX streams via ClosedXML, PDF goes
/// through QuestPDF under a <c>SemaphoreSlim</c> to cap concurrency.
/// </summary>
public interface IKpiReportRenderer
{
    /// <summary>
    /// Renders <paramref name="report"/> into the <paramref name="format"/> the caller
    /// requested. Returns the bytes + the content-type + the file name the
    /// endpoint should surface via <c>Content-Disposition: attachment</c>.
    /// </summary>
    /// <param name="report">The assembled report data.</param>
    /// <param name="format">One of <c>csv</c>, <c>xlsx</c>, <c>pdf</c>.</param>
    /// <param name="ct">Cancellation.</param>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="format"/> is not recognised.</exception>
    Task<RenderedReport> RenderAsync(ReportData report, ReportFormat format, CancellationToken ct);
}

/// <summary>Supported report formats.</summary>
public enum ReportFormat
{
    /// <summary>Comma-separated values, UTF-8 with BOM.</summary>
    Csv,

    /// <summary>Office Open XML spreadsheet (.xlsx).</summary>
    Xlsx,

    /// <summary>Portable Document Format.</summary>
    Pdf,
}

/// <summary>Output of a rendered report.</summary>
/// <param name="Bytes">The serialised file body.</param>
/// <param name="ContentType">HTTP content-type header value.</param>
/// <param name="FileName">Suggested file name (includes extension).</param>
public sealed record RenderedReport(byte[] Bytes, string ContentType, string FileName);

/// <summary>
/// The assembled data passed to the renderer. Each row is one snapshot day
/// per store, flattened — exactly what CSV/XLSX rows look like.
/// </summary>
/// <param name="Title">Report title displayed in the PDF header.</param>
/// <param name="GeneratedAt">UTC instant the report was produced.</param>
/// <param name="From">Inclusive start of the window.</param>
/// <param name="To">Inclusive end of the window.</param>
/// <param name="Rows">The per-day-per-store data rows.</param>
public sealed record ReportData(
    string Title,
    DateTimeOffset GeneratedAt,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<ReportRow> Rows);

/// <summary>One row in a KPI report.</summary>
/// <param name="Date">The day the metrics are for.</param>
/// <param name="StoreId">Store id (<c>null</c> for platform rows).</param>
/// <param name="StoreName">Display label for the store column.</param>
/// <param name="Metrics">Flattened metric values.</param>
public sealed record ReportRow(
    DateOnly Date,
    Guid? StoreId,
    string StoreName,
    KpiMetrics Metrics);
