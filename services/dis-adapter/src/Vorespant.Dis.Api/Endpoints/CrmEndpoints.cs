using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Endpoints;

internal static class CrmEndpoints
{
    public static IEndpointRouteBuilder MapCrmEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/crm").WithTags("crm");

        group.MapGet("/contacts/{contactId}", async (string contactId, ICrmFacade facade, CancellationToken ct)
            => await facade.GetContactAsync(contactId, ct) is { } c ? Results.Ok(c) : Results.NotFound());

        group.MapGet("/stores/{storeId}/contacts", async (string storeId, ICrmFacade facade, CancellationToken ct)
            => Results.Ok(await facade.GetContactsForStoreAsync(storeId, ct)));

        group.MapGet("/contacts/{contactId}/preferences", async (string contactId, ICrmFacade facade, CancellationToken ct)
            => await facade.GetPreferencesAsync(contactId, ct) is { } p ? Results.Ok(p) : Results.NotFound());

        group.MapPut("/contacts/{contactId}/preferences", async (
            string contactId,
            ContactPreferences prefs,
            ICrmFacade facade,
            CancellationToken ct) =>
        {
            await facade.UpsertPreferencesAsync(contactId, prefs, ct);
            return Results.NoContent();
        });

        return app;
    }
}
