using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Endpoints;

internal static class TomraEndpoints
{
    public static IEndpointRouteBuilder MapTomraEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/tomra").WithTags("tomra");

        group.MapGet("/stores/{storeId}/rvms", async (string storeId, ITomraFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetRvmStatusForStoreAsync(storeId, ct)));

        group.MapGet("/stores/{storeId}/alarms", async (string storeId, ITomraFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetActiveAlarmsForStoreAsync(storeId, ct)));

        group.MapGet("/stores/{storeId}/throughput", async (
            string storeId,
            DateTimeOffset from,
            DateTimeOffset to,
            ITomraFacade facade,
            CancellationToken ct)
            => Results.Ok(await facade.GetThroughputAsync(storeId, from, to, ct)));

        group.MapPost("/rvms/{rvmId}/reset", async (
            string rvmId,
            ResetRequest body,
            ITomraFacade facade,
            CancellationToken ct)
            => await facade.IssueResetCommandAsync(rvmId, body.Reason ?? "no reason given", ct)
                ? Results.Accepted()
                : Results.Problem("Reset rejected by RVM", statusCode: StatusCodes.Status502BadGateway));

        return app;
    }

    internal sealed record ResetRequest(string? Reason);
}
