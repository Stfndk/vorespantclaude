using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Ports;
using Vorespant.Cache;
using Vorespant.Domain;

namespace Vorespant.Application.Kpi.Queries;

/// <summary>
/// Rolls up KPIs across every store in a region for SCR-070 (Distriktchef).
/// Hovedkontor sees all stores in the region; Distriktchef is restricted to
/// stores their token grants.
/// </summary>
/// <remarks>
/// <para>
/// The handler pulls the region's store ids from <see cref="IKpiStoreDirectory"/>
/// then intersects with the caller's accessible stores (unless they are DRS
/// staff). An empty intersection returns a zero-row response — not 403 —
/// because the region may legitimately contain stores the caller is blind to
/// (e.g. different Distriktchef territories overlapping on postcode).
/// </para>
/// </remarks>
/// <param name="RegionId">Region identifier to roll up.</param>
/// <param name="From">Inclusive start date.</param>
/// <param name="To">Inclusive end date.</param>
public sealed record GetRegionOverviewQuery(
    string RegionId,
    DateOnly From,
    DateOnly To) : IRequest<RegionOverviewDto>;

/// <summary>Handler for <see cref="GetRegionOverviewQuery"/>.</summary>
public sealed class GetRegionOverviewQueryHandler
    : IRequestHandler<GetRegionOverviewQuery, RegionOverviewDto>
{
    private readonly IKpiSnapshotRepository _snapshots;
    private readonly IKpiStoreDirectory _stores;
    private readonly IUserContext _user;
    private readonly ICacheService _cache;
    private readonly KpiOptions _options;
    private readonly ILogger<GetRegionOverviewQueryHandler> _log;

    public GetRegionOverviewQueryHandler(
        IKpiSnapshotRepository snapshots,
        IKpiStoreDirectory stores,
        IUserContext user,
        ICacheService cache,
        IOptions<KpiOptions> options,
        ILogger<GetRegionOverviewQueryHandler> log)
    {
        _snapshots = snapshots ?? throw new ArgumentNullException(nameof(snapshots));
        _stores = stores ?? throw new ArgumentNullException(nameof(stores));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<RegionOverviewDto> Handle(GetRegionOverviewQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.RegionId))
        {
            throw new ArgumentException("RegionId is required.", nameof(request));
        }

        KpiWindow.Validate(request.From, request.To, _options.MaxWindowDays);

        // Only Distriktchef and above can read region overviews.
        if (!IsRegionReader(_user))
        {
            _log.LogWarning(
                "User {UserId} with role {Role} attempted to read region {RegionId}",
                _user.UserId, _user.Role, request.RegionId);
            throw new UnauthorizedAccessException(
                $"Caller role {_user.Role} cannot read region overviews.");
        }

        var key = _cache.BuildKey(
            $"kpi:region:{request.RegionId}:{request.From:yyyyMMdd}:{request.To:yyyyMMdd}:{_user.UserId}");

        return await _cache.GetOrSetAsync(key, _options.CacheTtl, async token =>
        {
            var regionStores = await _stores.GetStoreIdsForRegionAsync(request.RegionId, token)
                                             .ConfigureAwait(false);

            var accessible = ScopeToCallerAccessibleStores(regionStores, _user);

            if (accessible.Count == 0)
            {
                return new RegionOverviewDto(
                    RegionId: request.RegionId,
                    From: request.From,
                    To: request.To,
                    StoreCount: 0,
                    Totals: KpiMetrics.Empty,
                    Stores: Array.Empty<StoreBreakdown>());
            }

            var rows = await _snapshots
                .QueryAsync("store", accessible, request.From, request.To, token)
                .ConfigureAwait(false);

            var names = await _stores.GetNamesAsync(accessible, token).ConfigureAwait(false);

            return Project(request, accessible, rows, names);
        }, ct).ConfigureAwait(false);
    }

    private static bool IsRegionReader(IUserContext user)
    {
        if (user.IsDrsStaff)
        {
            return true;
        }

        return user.Role is VoresPantRole.Distriktchef
            or VoresPantRole.Hovedkontor;
    }

    private static IReadOnlyList<Guid> ScopeToCallerAccessibleStores(
        IReadOnlyList<Guid> regionStoreIds,
        IUserContext user)
    {
        if (user.IsDrsStaff || user.Role == VoresPantRole.Hovedkontor)
        {
            return regionStoreIds;
        }

        var allowed = user.StoreIds
            .Select(id => Guid.TryParse(id, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .ToHashSet();

        return regionStoreIds.Where(allowed.Contains).ToArray();
    }

    private static RegionOverviewDto Project(
        GetRegionOverviewQuery request,
        IReadOnlyList<Guid> accessibleStores,
        IReadOnlyList<KpiSnapshot> rows,
        IReadOnlyDictionary<Guid, string> names)
    {
        var totalsByStore = new Dictionary<Guid, KpiMetrics>();
        foreach (var storeId in accessibleStores)
        {
            totalsByStore[storeId] = KpiMetrics.Empty;
        }

        foreach (var row in rows)
        {
            if (row.StoreId is null)
            {
                continue;
            }

            var metrics = KpiMetrics.FromJson(row.MetricsJson);
            totalsByStore[row.StoreId.Value] = totalsByStore.TryGetValue(row.StoreId.Value, out var cur)
                ? cur.Plus(metrics)
                : metrics;
        }

        var breakdown = accessibleStores
            .Select(id => new StoreBreakdown(
                id,
                names.TryGetValue(id, out var label) ? label : "Unknown store",
                totalsByStore[id]))
            .OrderBy(b => b.StoreName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var regionTotals = breakdown.Aggregate(KpiMetrics.Empty, (acc, b) => acc.Plus(b.Totals));

        return new RegionOverviewDto(
            RegionId: request.RegionId,
            From: request.From,
            To: request.To,
            StoreCount: breakdown.Length,
            Totals: regionTotals,
            Stores: breakdown);
    }
}
