using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Ports;
using Vorespant.Cache;

namespace Vorespant.Application.Kpi.Queries;

/// <summary>
/// Loads a single store's KPI snapshot series across the requested window.
/// Backs the Købmand dashboard (SCR-040 / SCR-041).
/// </summary>
/// <remarks>
/// <para>
/// The window is inclusive on both ends. If <paramref name="From"/> is later
/// than <paramref name="To"/> the handler throws <see cref="ArgumentException"/>.
/// Windows larger than <c>KpiOptions.MaxWindowDays</c> throw the same — the
/// API layer maps that to 400 via the middleware.
/// </para>
/// <para>
/// Responses are cached for <c>KpiOptions.CacheTtl</c> in Redis under the key
/// <c>kpi:store:{storeId}:{from}:{to}</c>. A Redis outage transparently falls
/// back to the DB — the cache service is cache-aside with a circuit breaker.
/// </para>
/// </remarks>
/// <param name="StoreId">Store id to load.</param>
/// <param name="From">Inclusive start date (UTC calendar).</param>
/// <param name="To">Inclusive end date (UTC calendar).</param>
public sealed record GetStoreKpisQuery(
    Guid StoreId,
    DateOnly From,
    DateOnly To) : IRequest<StoreKpisDto>;

/// <summary>Handler for <see cref="GetStoreKpisQuery"/>.</summary>
public sealed class GetStoreKpisQueryHandler : IRequestHandler<GetStoreKpisQuery, StoreKpisDto>
{
    private readonly IKpiSnapshotRepository _snapshots;
    private readonly IKpiStoreDirectory _stores;
    private readonly IUserContext _user;
    private readonly ICacheService _cache;
    private readonly KpiOptions _options;
    private readonly ILogger<GetStoreKpisQueryHandler> _log;

    public GetStoreKpisQueryHandler(
        IKpiSnapshotRepository snapshots,
        IKpiStoreDirectory stores,
        IUserContext user,
        ICacheService cache,
        IOptions<KpiOptions> options,
        ILogger<GetStoreKpisQueryHandler> log)
    {
        _snapshots = snapshots ?? throw new ArgumentNullException(nameof(snapshots));
        _stores = stores ?? throw new ArgumentNullException(nameof(stores));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<StoreKpisDto> Handle(GetStoreKpisQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        KpiWindow.Validate(request.From, request.To, _options.MaxWindowDays);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to read KPIs for store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var key = _cache.BuildKey(
            $"kpi:store:{request.StoreId:N}:{request.From:yyyyMMdd}:{request.To:yyyyMMdd}");

        return await _cache.GetOrSetAsync(key, _options.CacheTtl, async token =>
        {
            var rows = await _snapshots
                .QueryAsync("store", new[] { request.StoreId }, request.From, request.To, token)
                .ConfigureAwait(false);

            var names = await _stores
                .GetNamesAsync(new[] { request.StoreId }, token)
                .ConfigureAwait(false);

            return Project(request, rows, names);
        }, ct).ConfigureAwait(false);
    }

    private static StoreKpisDto Project(
        GetStoreKpisQuery request,
        IReadOnlyList<KpiSnapshot> rows,
        IReadOnlyDictionary<Guid, string> names)
    {
        // Materialise an index by date so we can zero-fill days with no row.
        var byDate = rows
            .Where(r => r.StoreId == request.StoreId)
            .ToDictionary(r => r.SnapshotDate, KpiMetrics (r) => KpiMetrics.FromJson(r.MetricsJson));

        var series = new List<KpiDailyPoint>(capacity: request.To.DayNumber - request.From.DayNumber + 1);
        var totals = KpiMetrics.Empty;
        for (var d = request.From; d <= request.To; d = d.AddDays(1))
        {
            var m = byDate.TryGetValue(d, out var hit) ? hit : KpiMetrics.Empty;
            series.Add(new KpiDailyPoint(d, m));
            totals = totals.Plus(m);
        }

        var today = series[^1].Metrics;
        var storeName = names.TryGetValue(request.StoreId, out var label) ? label : "Unknown store";

        return new StoreKpisDto(
            StoreId: request.StoreId,
            StoreName: storeName,
            From: request.From,
            To: request.To,
            Totals: totals,
            Today: today,
            DailySeries: series);
    }
}
