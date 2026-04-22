using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Queries;

namespace Vorespant.Api.Modules.Kpi;

/// <summary>
/// KPI dashboards — per-store series (SCR-040/041), region roll-up (SCR-070),
/// and side-by-side store comparison (SCR-071). Backed by the nightly
/// aggregation job via the <c>vp.KpiSnapshot</c> table.
/// </summary>
/// <remarks>
/// <para>
/// All endpoints require authentication (group-level). Role scoping is
/// enforced inside each handler, not on the route:
/// Distriktchef/Hovedkontor/DRS staff for <c>/region</c>; store access is
/// enforced pointwise for <c>/store/{storeId}</c>.
/// </para>
/// <para>
/// Window validation (inverted ranges, or spans beyond <c>KpiOptions.MaxWindowDays</c>)
/// throws <see cref="ArgumentException"/> which the global exception middleware
/// maps to HTTP 400. A caller without access to a store or region triggers
/// <see cref="UnauthorizedAccessException"/> which maps to 403.
/// </para>
/// </remarks>
public static class KpiEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/kpi").WithTags("KPI").RequireAuthorization();

        // GET /api/v1/kpi/store/{storeId}?from=yyyy-MM-dd&to=yyyy-MM-dd
        group.MapGet("/store/{storeId:guid}", GetStoreKpis)
             .WithName("GetStoreKpis")
             .Produces<StoreKpisDto>()
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden);

        // GET /api/v1/kpi/region/{regionId}?from=yyyy-MM-dd&to=yyyy-MM-dd
        group.MapGet("/region/{regionId}", GetRegionOverview)
             .WithName("GetRegionOverview")
             .Produces<RegionOverviewDto>()
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden);

        // GET /api/v1/kpi/compare?storeIds=a,b,c&on=yyyy-MM-dd
        group.MapGet("/compare", CompareStores)
             .WithName("CompareStores")
             .Produces<StoreComparisonDto>()
             .ProducesValidationProblem();
    }

    /// <summary>Daily KPI series for a single store over a date window.</summary>
    private static async Task<Ok<StoreKpisDto>> GetStoreKpis(
        Guid storeId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new GetStoreKpisQuery(storeId, from, to), ct);
        return TypedResults.Ok(dto);
    }

    /// <summary>Region-level roll-up with a per-store breakdown.</summary>
    private static async Task<Ok<RegionOverviewDto>> GetRegionOverview(
        string regionId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new GetRegionOverviewQuery(regionId, from, to), ct);
        return TypedResults.Ok(dto);
    }

    /// <summary>Side-by-side comparison of up to 10 stores on a single date.</summary>
    private static async Task<Ok<StoreComparisonDto>> CompareStores(
        [FromQuery] string storeIds,
        [FromQuery] DateOnly on,
        IMediator mediator,
        CancellationToken ct)
    {
        var ids = ParseStoreIds(storeIds);
        var dto = await mediator.Send(new GetStoreComparisonQuery(ids, on), ct);
        return TypedResults.Ok(dto);
    }

    /// <summary>
    /// Parse a comma-separated list of GUIDs. Whitespace is ignored; invalid
    /// entries throw <see cref="ArgumentException"/> (mapped to 400).
    /// </summary>
    /// <remarks>
    /// Returns <see cref="Guid"/>[] rather than <see cref="IReadOnlyList{T}"/>
    /// — CA1859 flags the interface return type here because the method is
    /// <c>private static</c>, every code path already allocates a concrete
    /// array, and the only caller passes the result straight into a
    /// <c>GetStoreComparisonQuery</c> positional parameter. Returning the
    /// concrete array saves a virtual-dispatch pass on the enumeration.
    /// </remarks>
    private static Guid[] ParseStoreIds(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("storeIds query parameter is required.", nameof(raw));
        }

        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var ids = new Guid[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!Guid.TryParse(parts[i], out var g))
            {
                throw new ArgumentException($"storeIds contained an invalid GUID: '{parts[i]}'", nameof(raw));
            }
            ids[i] = g;
        }

        return ids;
    }
}
