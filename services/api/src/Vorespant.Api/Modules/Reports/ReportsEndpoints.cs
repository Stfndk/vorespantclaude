using MediatR;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Kpi.Queries;

namespace Vorespant.Api.Modules.Reports;

/// <summary>
/// Report builder — SCR-080/081. Streams CSV, XLSX or PDF downloads for a
/// date window across a configurable set of stores.
/// </summary>
/// <remarks>
/// <para>
/// Role scoping is enforced in the handler: DRS staff + Hovedkontor see
/// everything they ask for; Distriktchef/Købmand/Souschef are narrowed to
/// stores <see cref="Vorespant.Application.Ports.IUserContext.CanAccessStore"/>
/// recognises. An empty accessible set returns an empty file — not 403 — so
/// the UI can always link to a download.
/// </para>
/// <para>
/// Reports are NOT cached. Each request is a one-shot download with
/// highly-variable inputs; the underlying snapshot rows are small so the
/// DB cost is minimal. PDF rendering is CPU-heavy so the renderer itself
/// caps concurrent PDFs with a <c>SemaphoreSlim</c>.
/// </para>
/// <para>
/// Rows cap at <c>KpiOptions.MaxReportRows</c> (50 × 31 = 1550 by default).
/// Exceeding the cap throws <see cref="ArgumentException"/> → HTTP 400 with
/// a message telling the caller to narrow the window or the store list.
/// </para>
/// </remarks>
public static class ReportsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/reports").WithTags("Reports").RequireAuthorization();

        // POST /api/v1/reports — body carries store list, window, format.
        group.MapPost("/", BuildReport)
             .WithName("BuildKpiReport")
             .Produces(StatusCodes.Status200OK)
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// Build a KPI report in the requested format and stream the bytes back
    /// with a <c>Content-Disposition: attachment</c> filename. Returns 400
    /// if the window is invalid or the estimated row count exceeds the cap.
    /// </summary>
    private static async Task<IResult> BuildReport(
        [FromBody] BuildReportRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        if (body is null)
        {
            return Results.BadRequest(new { error = "Request body is required." });
        }

        var format = ParseFormat(body.Format);

        var rendered = await mediator.Send(
            new BuildReportQuery(
                StoreIds: body.StoreIds ?? Array.Empty<Guid>(),
                From: body.From,
                To: body.To,
                Format: format,
                Title: body.Title),
            ct);

        return Results.File(rendered.Bytes, rendered.ContentType, rendered.FileName);
    }

    /// <summary>
    /// Parses the caller's <c>format</c> string into the internal
    /// <see cref="ReportFormat"/> enum. Accepts case-insensitive
    /// <c>csv</c> / <c>xlsx</c> / <c>pdf</c>.
    /// </summary>
    private static ReportFormat ParseFormat(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("format is required (csv, xlsx, or pdf).", nameof(raw));
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "csv" => ReportFormat.Csv,
            "xlsx" => ReportFormat.Xlsx,
            "pdf" => ReportFormat.Pdf,
            _ => throw new ArgumentException(
                $"Unsupported format '{raw}'. Use csv, xlsx, or pdf.", nameof(raw)),
        };
    }
}

/// <summary>
/// Request body for <c>POST /api/v1/reports</c>. An empty or absent
/// <see cref="StoreIds"/> list means "every store the caller can see".
/// </summary>
/// <param name="StoreIds">Stores to include. Null/empty = all accessible.</param>
/// <param name="From">Inclusive start date (UTC calendar).</param>
/// <param name="To">Inclusive end date (UTC calendar).</param>
/// <param name="Format">Output format: <c>csv</c> | <c>xlsx</c> | <c>pdf</c>.</param>
/// <param name="Title">Optional display title used in the PDF header.</param>
public sealed record BuildReportRequest(
    IReadOnlyList<Guid>? StoreIds,
    DateOnly From,
    DateOnly To,
    string Format,
    string? Title = null);
