using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Endpoints;

internal static class ZylincEndpoints
{
    public static IEndpointRouteBuilder MapZylincEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/zylinc").WithTags("zylinc");

        group.MapGet("/stores/{storeId}/cases", async (string storeId, IZylincFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetOpenCasesForStoreAsync(storeId, ct)));

        group.MapGet("/cases/{caseId}", async (string caseId, IZylincFacade facade, CancellationToken ct)
            => await facade.GetCaseAsync(caseId, ct) is { } c ? Results.Ok(c) : Results.NotFound());

        group.MapPost("/cases", async (NewZylincCase body, IZylincFacade facade, CancellationToken ct)
            => Results.Created($"/zylinc/cases/{await facade.CreateCaseAsync(body, ct)}", null));

        return app;
    }
}
