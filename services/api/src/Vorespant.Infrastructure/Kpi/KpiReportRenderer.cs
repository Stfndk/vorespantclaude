using System.Buffers;
using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Vorespant.Application.Kpi;
using Vorespant.Application.Kpi.Ports;

namespace Vorespant.Infrastructure.Kpi;

/// <summary>
/// Renders <see cref="ReportData"/> into CSV, XLSX or PDF bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>CSV.</b> UTF-8 BOM, RFC-4180 quoting on fields containing comma,
/// quote, or newline. Excel on Danish locale needs the BOM to interpret UTF-8
/// — without it Danish characters render as mojibake.
/// </para>
/// <para>
/// <b>XLSX.</b> Streamed through ClosedXML. The workbook is written to a
/// <see cref="MemoryStream"/> rather than a file — acceptable because the
/// report-row cap (<c>KpiOptions.MaxReportRows</c>) bounds memory. Larger
/// reports would move to the async jobs queue (COMP-008 tail).
/// </para>
/// <para>
/// <b>PDF.</b> QuestPDF is CPU-bound; a <see cref="SemaphoreSlim"/> caps
/// concurrent renders at <see cref="KpiOptions.MaxConcurrentPdf"/> so a
/// burst of report requests cannot pin the ACA container. Callers that don't
/// get a slot wait — the request still completes, just with tail latency.
/// </para>
/// </remarks>
public sealed class KpiReportRenderer : IKpiReportRenderer, IDisposable
{
    // ClosedXML column header order must match the CSV + PDF table in case the
    // three formats are cross-checked by QA for "same numbers".
    private static readonly string[] ColumnHeaders =
    {
        "Date",
        "Store ID",
        "Store",
        "Visits completed",
        "Visits auto-approved",
        "Visits escalated",
        "Visits cancelled",
        "RVM alarms opened",
        "RVM resets succeeded",
        "RVM resets failed",
        "Service cases opened",
        "Service cases resolved",
        "Deposit receipts",
        "Deposit refunded (DKK)",
        "Active staff",
    };

    // Column labels for the PDF summary table. Pulled out to a static field
    // to satisfy CA1861 (prefer `static readonly` fields over constant array
    // arguments) — the header loop ran over a fresh `new[] { ... }` each
    // render which allocates unnecessarily on a hot export path.
    private static readonly string[] PdfHeaderLabels =
    {
        "Date", "Store", "Vis", "Auto", "Esc", "Cxl",
        "Alarms", "Resets✓", "Resets✗",
        "Cases+", "Cases-", "Rcpts", "DKK",
    };

    // Cached SearchValues<char> for RFC-4180 CSV quoting probe. Satisfies
    // CA1870 (use a cached SearchValues instance) and CA1861 simultaneously —
    // the former `v.IndexOfAny(new[] { ',', '"', '\n', '\r' })` allocated an
    // array and paid a linear scan per call; SearchValues offers a vectorised
    // SIMD-accelerated search over the cached set.
    private static readonly SearchValues<char> CsvQuotingTriggers =
        SearchValues.Create(",\"\n\r");

    private readonly SemaphoreSlim _pdfGate;
    private readonly KpiOptions _options;

    public KpiReportRenderer(IOptions<KpiOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _pdfGate = new SemaphoreSlim(_options.MaxConcurrentPdf, _options.MaxConcurrentPdf);

        // QuestPDF is a commercial library but free for companies with
        // revenue < $1M; we're under the threshold. Community license stamp
        // is required on startup.
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <inheritdoc />
    public Task<RenderedReport> RenderAsync(ReportData report, ReportFormat format, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(report);

        return format switch
        {
            ReportFormat.Csv => Task.FromResult(RenderCsv(report)),
            ReportFormat.Xlsx => Task.FromResult(RenderXlsx(report)),
            ReportFormat.Pdf => RenderPdfAsync(report, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported report format."),
        };
    }

    private static RenderedReport RenderCsv(ReportData report)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        sb.Append('\uFEFF'); // UTF-8 BOM for Excel compatibility
        sb.AppendLine(string.Join(",", ColumnHeaders.Select(EscapeCsv)));

        foreach (var row in report.Rows)
        {
            var values = new[]
            {
                row.Date.ToString("yyyy-MM-dd", inv),
                row.StoreId?.ToString() ?? string.Empty,
                row.StoreName,
                row.Metrics.VisitsCompleted.ToString(inv),
                row.Metrics.VisitsAutoApproved.ToString(inv),
                row.Metrics.VisitsEscalated.ToString(inv),
                row.Metrics.VisitsCancelled.ToString(inv),
                row.Metrics.RvmAlarmsOpened.ToString(inv),
                row.Metrics.RvmResetsSucceeded.ToString(inv),
                row.Metrics.RvmResetsFailed.ToString(inv),
                row.Metrics.ServiceCasesOpened.ToString(inv),
                row.Metrics.ServiceCasesResolved.ToString(inv),
                row.Metrics.DepositReceiptsCount.ToString(inv),
                (row.Metrics.DepositRefundedOre / 100m).ToString("F2", inv),
                row.Metrics.ActiveStaffCount.ToString(inv),
            };

            sb.AppendLine(string.Join(",", values.Select(EscapeCsv)));
        }

        return new RenderedReport(
            Bytes: Encoding.UTF8.GetBytes(sb.ToString()),
            ContentType: "text/csv; charset=utf-8",
            FileName: BuildFileName(report, "csv"));
    }

    private static RenderedReport RenderXlsx(ReportData report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("KPI");

        // Header
        for (var c = 0; c < ColumnHeaders.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = ColumnHeaders[c];
            sheet.Cell(1, c + 1).Style.Font.Bold = true;
            sheet.Cell(1, c + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#93c24c"); // DRS green
            sheet.Cell(1, c + 1).Style.Font.FontColor = XLColor.White;
        }

        // Rows
        for (var i = 0; i < report.Rows.Count; i++)
        {
            var row = report.Rows[i];
            var r = i + 2;
            sheet.Cell(r, 1).Value = row.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(r, 1).Style.DateFormat.Format = "yyyy-mm-dd";
            sheet.Cell(r, 2).Value = row.StoreId?.ToString() ?? string.Empty;
            sheet.Cell(r, 3).Value = row.StoreName;
            sheet.Cell(r, 4).Value = row.Metrics.VisitsCompleted;
            sheet.Cell(r, 5).Value = row.Metrics.VisitsAutoApproved;
            sheet.Cell(r, 6).Value = row.Metrics.VisitsEscalated;
            sheet.Cell(r, 7).Value = row.Metrics.VisitsCancelled;
            sheet.Cell(r, 8).Value = row.Metrics.RvmAlarmsOpened;
            sheet.Cell(r, 9).Value = row.Metrics.RvmResetsSucceeded;
            sheet.Cell(r, 10).Value = row.Metrics.RvmResetsFailed;
            sheet.Cell(r, 11).Value = row.Metrics.ServiceCasesOpened;
            sheet.Cell(r, 12).Value = row.Metrics.ServiceCasesResolved;
            sheet.Cell(r, 13).Value = row.Metrics.DepositReceiptsCount;
            sheet.Cell(r, 14).Value = row.Metrics.DepositRefundedOre / 100m;
            sheet.Cell(r, 14).Style.NumberFormat.Format = "#,##0.00";
            sheet.Cell(r, 15).Value = row.Metrics.ActiveStaffCount;
        }

        sheet.Columns().AdjustToContents();
        if (report.Rows.Count > 0)
        {
            sheet.SheetView.FreezeRows(1);
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new RenderedReport(
            Bytes: stream.ToArray(),
            ContentType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            FileName: BuildFileName(report, "xlsx"));
    }

    private async Task<RenderedReport> RenderPdfAsync(ReportData report, CancellationToken ct)
    {
        await _pdfGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(20);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9).FontColor("#575756"));

                    page.Header().Column(col =>
                    {
                        col.Item().Text(report.Title).FontSize(16).Bold().FontColor("#2b6b32");
                        col.Item().Text($"{report.From:yyyy-MM-dd} – {report.To:yyyy-MM-dd}   •   Generated {report.GeneratedAt:yyyy-MM-dd HH:mm} UTC")
                            .FontSize(9)
                            .FontColor("#7a7a79");
                    });

                    page.Content().PaddingVertical(10).Table(table =>
                    {
                        table.ColumnsDefinition(cd =>
                        {
                            cd.ConstantColumn(70);   // Date
                            cd.RelativeColumn(2);    // Store
                            cd.RelativeColumn(1);    // Visits
                            cd.RelativeColumn(1);    // Auto
                            cd.RelativeColumn(1);    // Esc
                            cd.RelativeColumn(1);    // Cxl
                            cd.RelativeColumn(1);    // Alarms
                            cd.RelativeColumn(1);    // Resets ok
                            cd.RelativeColumn(1);    // Resets fail
                            cd.RelativeColumn(1);    // Cases open
                            cd.RelativeColumn(1);    // Cases res
                            cd.RelativeColumn(1);    // Receipts
                            cd.RelativeColumn(1);    // DKK
                        });

                        table.Header(header =>
                        {
                            foreach (var label in PdfHeaderLabels)
                            {
                                header.Cell()
                                      .Background("#93c24c")
                                      .Padding(4)
                                      .Text(label)
                                      .FontColor(Colors.White)
                                      .Bold();
                            }
                        });

                        var inv = CultureInfo.InvariantCulture;
                        foreach (var row in report.Rows)
                        {
                            table.Cell().Padding(3).Text(row.Date.ToString("yyyy-MM-dd", inv));
                            table.Cell().Padding(3).Text(row.StoreName);
                            table.Cell().Padding(3).Text(row.Metrics.VisitsCompleted.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.VisitsAutoApproved.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.VisitsEscalated.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.VisitsCancelled.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.RvmAlarmsOpened.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.RvmResetsSucceeded.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.RvmResetsFailed.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.ServiceCasesOpened.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.ServiceCasesResolved.ToString(inv));
                            table.Cell().Padding(3).Text(row.Metrics.DepositReceiptsCount.ToString(inv));
                            table.Cell().Padding(3).Text((row.Metrics.DepositRefundedOre / 100m).ToString("F2", inv));
                        }
                    });

                    page.Footer().AlignRight().Text(t =>
                    {
                        t.Span("Page ").FontSize(8);
                        t.CurrentPageNumber().FontSize(8);
                        t.Span(" / ").FontSize(8);
                        t.TotalPages().FontSize(8);
                    });
                });
            });

            var bytes = doc.GeneratePdf();
            return new RenderedReport(
                Bytes: bytes,
                ContentType: "application/pdf",
                FileName: BuildFileName(report, "pdf"));
        }
        finally
        {
            _pdfGate.Release();
        }
    }

    private static string BuildFileName(ReportData report, string ext) =>
        $"vorespant-kpi-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.{ext}";

    /// <summary>RFC-4180 CSV escaping — wraps fields containing "," " or newline.</summary>
    /// <param name="v">Raw field value.</param>
    private static string EscapeCsv(string v)
    {
        if (string.IsNullOrEmpty(v))
        {
            return string.Empty;
        }

        var needsQuoting = v.AsSpan().ContainsAny(CsvQuotingTriggers);
        if (!needsQuoting)
        {
            return v;
        }

        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _pdfGate.Dispose();
    }
}
