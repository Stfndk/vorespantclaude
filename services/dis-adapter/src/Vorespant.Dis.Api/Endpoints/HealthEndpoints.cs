namespace Vorespant.Dis.Api.Endpoints;

internal static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        // Liveness — is the process up?
        app.MapGet("/health/live", () => Results.Ok(new { status = "alive" }))
            .WithTags("health")
            .AllowAnonymous();

        // Readiness — for stub mode, always ready. Real mode will ping DIS.
        app.MapGet("/health/ready", (IConfiguration config) =>
        {
            var stubMode = string.IsNullOrWhiteSpace(config["DIS_BASE_URL"]);
            return Results.Ok(new
            {
                status = "ready",
                mode = stubMode ? "stub" : "live",
            });
        })
            .WithTags("health")
            .AllowAnonymous();

        return app;
    }
}
