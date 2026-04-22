using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Endpoints;

/// <summary>
/// Internal HTTP surface over <see cref="INavisionFacade"/>. Consumed by the main Vorespant API
/// through a managed-identity–authenticated HttpClient (see architecture COMP-003 → COMP-015).
/// </summary>
internal static class NavisionEndpoints
{
    public static IEndpointRouteBuilder MapNavisionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/navision").WithTags("navision");

        group.MapGet("/chains", async (INavisionFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetChainsAsync(ct)));

        group.MapGet("/chains/{chainId}/stores", async (string chainId, INavisionFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetStoresForChainAsync(chainId, ct)));

        group.MapGet("/stores/{storeId}", async (string storeId, INavisionFacade facade, CancellationToken ct)
            => await facade.GetStoreAsync(storeId, ct) is { } store ? Results.Ok(store) : Results.NotFound());

        group.MapGet("/skus", async (INavisionFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetSkusAsync(ct)));

        return app;
    }
}
