namespace Vorespant.Api.Modules.Admin;

/// <summary>
/// DRS-staff-only endpoints: store admin, user admin, content admin, system controls.
/// </summary>
public static class AdminEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/admin").WithTags("Admin").RequireAuthorization("RequireDrsStaff");

        group.MapGet("/version",               () => Results.Ok(new
        {
            service = "vorespant-api",
            version = Environment.GetEnvironmentVariable("GIT_SHA") ?? "local",
        }));
        group.MapPost("/app/version-check",    () => Results.Ok(new { placeholder = "force-upgrade check" }));
    }
}
