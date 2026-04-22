using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Vorespant.Application.Kpi;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Infrastructure.Kpi;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Smoke tests for <see cref="KpiReportRenderer"/>. Confirms that all three
/// formats produce non-empty, correctly-shaped bytes. The heavy content-level
/// checks live in integration tests — here we prove the renderer itself
/// doesn't throw on the happy path and that signatures/file names line up.
/// </summary>
public class KpiReportRendererTests
{
    [Fact]
    public async Task Csv_has_bom_and_headers()
    {
        using var renderer = NewRenderer();
        var data = SampleData();

        var rendered = await renderer.RenderAsync(data, ReportFormat.Csv, CancellationToken.None);

        rendered.ContentType.Should().StartWith("text/csv");
        rendered.FileName.Should().EndWith(".csv");

        var utf8 = Encoding.UTF8.GetString(rendered.Bytes);
        utf8[0].Should().Be('\uFEFF', "Excel needs the BOM to parse Danish characters");
        utf8.Should().Contain("Date,Store ID,Store,Visits completed");
        utf8.Should().Contain("Netto Amagerbro");
    }

    [Fact]
    public async Task Xlsx_starts_with_zip_signature()
    {
        using var renderer = NewRenderer();
        var rendered = await renderer.RenderAsync(SampleData(), ReportFormat.Xlsx, CancellationToken.None);

        rendered.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        rendered.FileName.Should().EndWith(".xlsx");
        // XLSX files are zip archives — begin with "PK\x03\x04"
        rendered.Bytes.Take(4).Should().ContainInOrder((byte)'P', (byte)'K', (byte)0x03, (byte)0x04);
    }

    [Fact]
    public async Task Pdf_starts_with_pdf_magic_bytes()
    {
        using var renderer = NewRenderer();
        var rendered = await renderer.RenderAsync(SampleData(), ReportFormat.Pdf, CancellationToken.None);

        rendered.ContentType.Should().Be("application/pdf");
        rendered.FileName.Should().EndWith(".pdf");
        // PDF files begin with "%PDF-"
        Encoding.ASCII.GetString(rendered.Bytes, 0, 5).Should().Be("%PDF-");
    }

    private static KpiReportRenderer NewRenderer() =>
        new(Options.Create(new KpiOptions()));

    private static ReportData SampleData() => new(
        Title: "Weekly report",
        GeneratedAt: new DateTimeOffset(2026, 04, 21, 8, 0, 0, TimeSpan.Zero),
        From: new DateOnly(2026, 04, 14),
        To: new DateOnly(2026, 04, 20),
        Rows: new[]
        {
            new ReportRow(
                Date: new DateOnly(2026, 04, 14),
                StoreId: Guid.NewGuid(),
                StoreName: "Netto Amagerbro",
                Metrics: new KpiMetrics(
                    VisitsCompleted: 12, VisitsAutoApproved: 9, VisitsEscalated: 2, VisitsCancelled: 1,
                    RvmAlarmsOpened: 3, RvmResetsSucceeded: 2, RvmResetsFailed: 1,
                    ServiceCasesOpened: 1, ServiceCasesResolved: 1,
                    DepositReceiptsCount: 84, DepositRefundedOre: 21450, ActiveStaffCount: 4)),
        });
}
