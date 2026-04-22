using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Ports;

namespace Vorespant.Application.Kpi.Queries;

/// <summary>
/// Side-by-side comparison of N stores' latest day-snapshot (SCR-071).
/// The handler intersects the requested store ids with the caller's access
/// set and returns only the visible stores.
/// </summary>
/// <remarks>
/// <para>
/// Caller sees only stores they can access. Passing a store they cannot see
/// is silently dropped (not 403) — the screen is a "compare what I can see"
/// tool, not an access-oracle. DRS staff always see every store in the set.
/// </para>
/// </remarks>
/// <param name="StoreIds">Stores to compare.</param>
/// <param name="On">Comparison date (uses the latest snapshot on or before).</param>
public sealed record GetStoreComparisonQuery(
    IReadOnlyList<Guid> StoreIds,
    DateOnly On) : IRequest<StoreComparisonDto>;

/// <summary>Handler for <see cref="GetStoreComparisonQuery"/>.</summary>
public sealed class GetStoreComparisonQueryHandler
    : IRequestHandler<GetStoreComparisonQuery, StoreComparisonDto>
{
    private const int MaxStores = 10;

    private readonly IKpiSnapshotRepository _snapshots;
    private readonly IKpiStoreDirectory _stores;
    private readonly IUserContext _user;
    private readonly ILogger<GetStoreComparisonQueryHandler> _log;

    public GetStoreComparisonQueryHandler(
        IKpiSnapshotRepository snapshots,
        IKpiStoreDirectory stores,
        IUserContext user,
        ILogger<GetStoreComparisonQueryHandler> log)
    {
        _snapshots = snapshots ?? throw new ArgumentNullException(nameof(snapshots));
        _stores = stores ?? throw new ArgumentNullException(nameof(stores));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<StoreComparisonDto> Handle(GetStoreComparisonQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.StoreIds.Count == 0)
        {
            throw new ArgumentException("At least one storeId is required.", nameof(request));
        }

        if (request.StoreIds.Count > MaxStores)
        {
            throw new ArgumentException(
                $"Cannot compare more than {MaxStores} stores in one call.",
                nameof(request));
        }

        var accessible = _user.IsDrsStaff
            ? request.StoreIds
            : request.StoreIds.Where(id => _user.CanAccessStore(id.ToString())).ToArray();

        if (accessible.Count != request.StoreIds.Count)
        {
            _log.LogInformation(
                "User {UserId} compare-filter: {Filtered} of {Requested} stores were accessible",
                _user.UserId, accessible.Count, request.StoreIds.Count);
        }

        if (accessible.Count == 0)
        {
            return new StoreComparisonDto(On: request.On, Stores: Array.Empty<StoreBreakdown>());
        }

        var rows = await _snapshots.GetLatestPerStoreAsync(accessible, request.On, ct).ConfigureAwait(false);
        var names = await _stores.GetNamesAsync(accessible, ct).ConfigureAwait(false);

        var metricsByStore = rows
            .Where(r => r.StoreId is not null)
            .ToDictionary(r => r.StoreId!.Value, KpiMetrics (r) => KpiMetrics.FromJson(r.MetricsJson));

        var breakdown = accessible
            .Select(id => new StoreBreakdown(
                id,
                names.TryGetValue(id, out var label) ? label : "Unknown store",
                metricsByStore.TryGetValue(id, out var m) ? m : KpiMetrics.Empty))
            .OrderBy(b => b.StoreName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new StoreComparisonDto(On: request.On, Stores: breakdown);
    }
}
