using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Ports;
using Vorespant.Common;
using Vorespant.Domain;

namespace Vorespant.Application.Kpi.Queries;

/// <summary>
/// Builds a KPI report for SCR-080 / SCR-081. Outputs CSV, XLSX or PDF bytes
/// ready for <c>Content-Disposition: attachment</c>.
/// </summary>
/// <remarks>
/// <para>
/// Stores are scoped to the caller: DRS staff + Hovedkontor see every id in
/// <paramref name="StoreIds"/>; Distriktchef + Købmand are narrowed by
/// <see cref="IUserContext.CanAccessStore"/>. Passing a store they cannot
/// see is dropped silently — matches the comparison screen's semantics.
/// </para>
/// <para>
/// Reports are not cached in Redis — they are one-shot downloads with
/// highly-variable inputs; the cache hit rate would be near zero. The
/// underlying snapshot rows are small, so the DB load is negligible.
/// The renderer caps concurrent PDFs with a <c>SemaphoreSlim</c>.
/// </para>
/// </remarks>
/// <param name="StoreIds">Store ids to include. Empty means "all stores the caller can see".</param>
/// <param name="From">Inclusive start.</param>
/// <param name="To">Inclusive end.</param>
/// <param name="Format">Output format.</param>
/// <param name="Title">Optional display title for the PDF header. Defaults to "KPI Report".</param>
public sealed record BuildReportQuery(
    IReadOnlyList<Guid> StoreIds,
    DateOnly From,
    DateOnly To,
    ReportFormat Format,
    string? Title = null) : IRequest<RenderedReport>;

/// <summary>Handler for <see cref="BuildReportQuery"/>.</summary>
public sealed class BuildReportQueryHandler : IRequestHandler<BuildReportQuery, RenderedReport>
{
    private readonly IKpiSnapshotRepository _snapshots;
    private readonly IKpiStoreDirectory _stores;
    private readonly IKpiReportRenderer _renderer;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly KpiOptions _options;
    private readonly ILogger<BuildReportQueryHandler> _log;

    public BuildReportQueryHandler(
        IKpiSnapshotRepository snapshots,
        IKpiStoreDirectory stores,
        IKpiReportRenderer renderer,
        IUserContext user,
        IClock clock,
        IOptions<KpiOptions> options,
        ILogger<BuildReportQueryHandler> log)
    {
        _snapshots = snapshots ?? throw new ArgumentNullException(nameof(snapshots));
        _stores = stores ?? throw new ArgumentNullException(nameof(stores));
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<RenderedReport> Handle(BuildReportQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        KpiWindow.Validate(request.From, request.To, _options.MaxWindowDays);

        var accessible = ResolveAccessibleStores(request.StoreIds);
        if (accessible.Count == 0)
        {
            _log.LogInformation(
                "User {UserId} requested a report with no accessible stores — producing an empty file",
                _user.UserId);
        }

        var estimatedRows = accessible.Count * (request.To.DayNumber - request.From.DayNumber + 1);
        if (estimatedRows > _options.MaxReportRows)
        {
            throw new ArgumentException(
                $"Estimated {estimatedRows} rows exceeds the cap of {_options.MaxReportRows}. "
              + $"Narrow the window or the store list.",
                nameof(request));
        }

        var rows = accessible.Count == 0
            ? Array.Empty<KpiSnapshot>()
            : await _snapshots.QueryAsync("store", accessible, request.From, request.To, ct)
                              .ConfigureAwait(false);

        // Materialise to a concrete Dictionary<> — Flatten's helper is
        // private and CA1859 flags the IReadOnlyDictionary parameter because
        // TryGetValue through the interface adds a virtual-dispatch pass on
        // the per-row hot loop. The small copy is cheaper than the hits.
        var names = accessible.Count == 0
            ? new Dictionary<Guid, string>()
            : new Dictionary<Guid, string>(
                await _stores.GetNamesAsync(accessible, ct).ConfigureAwait(false));

        var reportRows = Flatten(request, accessible, rows, names);

        var report = new ReportData(
            Title: string.IsNullOrWhiteSpace(request.Title) ? "KPI Report" : request.Title!,
            GeneratedAt: _clock.UtcNow,
            From: request.From,
            To: request.To,
            Rows: reportRows);

        return await _renderer.RenderAsync(report, request.Format, ct).ConfigureAwait(false);
    }

    private IReadOnlyList<Guid> ResolveAccessibleStores(IReadOnlyList<Guid> requested)
    {
        if (_user.IsDrsStaff)
        {
            return requested;
        }

        if (requested.Count == 0)
        {
            // "all stores the caller can see"
            return _user.StoreIds
                .Select(id => Guid.TryParse(id, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty)
                .ToArray();
        }

        if (_user.Role == VoresPantRole.Hovedkontor)
        {
            return requested; // chain-scoped user has wildcard on their chain
        }

        return requested.Where(id => _user.CanAccessStore(id.ToString())).ToArray();
    }

    // Concrete Dictionary parameter — CA1859 flags the IReadOnlyDictionary
    // interface here because TryGetValue on the hot per-row loop pays a
    // virtual-dispatch cost the concrete Dictionary struct enumerator avoids.
    // Flatten is private static, so the public surface is unchanged.
    private static IReadOnlyList<ReportRow> Flatten(
        BuildReportQuery request,
        IReadOnlyList<Guid> stores,
        IReadOnlyList<KpiSnapshot> rows,
        Dictionary<Guid, string> names)
    {
        if (stores.Count == 0)
        {
            return Array.Empty<ReportRow>();
        }

        var byStoreAndDate = rows
            .Where(r => r.StoreId is not null)
            .GroupBy(r => r.StoreId!.Value)
            .ToDictionary(
                g => g.Key,
                g => g.ToDictionary(
                    r => r.SnapshotDate,
                    KpiMetrics (r) => KpiMetrics.FromJson(r.MetricsJson)));

        var flat = new List<ReportRow>(capacity: stores.Count * (request.To.DayNumber - request.From.DayNumber + 1));
        foreach (var storeId in stores)
        {
            var label = names.TryGetValue(storeId, out var n) ? n : "Unknown store";
            byStoreAndDate.TryGetValue(storeId, out var byDate);
            for (var d = request.From; d <= request.To; d = d.AddDays(1))
            {
                var metrics = byDate is not null && byDate.TryGetValue(d, out var m)
                    ? m
                    : KpiMetrics.Empty;
                flat.Add(new ReportRow(d, storeId, label, metrics));
            }
        }

        return flat;
    }
}
