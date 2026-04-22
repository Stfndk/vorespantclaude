using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Profile.Commands;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Queries;

namespace Vorespant.Api.Modules.Profile;

/// <summary>
/// Profile + Onboarding endpoints. Backs journey JRN-006 — the user's
/// boot-time "who am I" call plus the editable-fields patch. The CVR lookup +
/// staff-invite surfaces that round out JRN-006 are deferred to a follow-up
/// task once the Graph API workforce adapter ships (COMP-007 TASK-002).
/// </summary>
public static class ProfileEndpoints
{
    /// <summary>Wire the <c>/api/v1/profile/*</c> routes into the supplied group.</summary>
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/profile").WithTags("Profile").RequireAuthorization();

        group.MapGet("/me", GetMe)
            .WithName("GetMyProfile")
            .Produces<UserProfileDto>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPatch("/me", UpdateMe)
            .WithName("UpdateMyProfile")
            .Produces<UserProfileDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        // Onboarding + staff invite stubs remain 501 until the Graph API
        // adapter lands. They are intentionally advertised in OpenAPI so the
        // mobile/web clients can compile against the contract.
        group.MapPost("/onboarding", OnboardingNotImplemented)
            .WithName("OnboardStore")
            .Produces(StatusCodes.Status501NotImplemented);

        group.MapPost("/staff/invite", InviteNotImplemented)
            .WithName("InviteStaff")
            .Produces(StatusCodes.Status501NotImplemented);
    }

    private static async Task<Ok<UserProfileDto>> GetMe(
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var profile = await mediator.Send(new GetMyProfileQuery(), ct);
        return TypedResults.Ok(profile);
    }

    private static async Task<Ok<UserProfileDto>> UpdateMe(
        [FromBody] UpdateMyProfileCommand command,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var profile = await mediator.Send(command, ct);
        return TypedResults.Ok(profile);
    }

    private static IResult OnboardingNotImplemented() =>
        Results.Problem(
            title: "Store onboarding not yet implemented.",
            detail: "Blocked by Graph API / DIS CVR integration — COMP-007 TASK-002.",
            statusCode: StatusCodes.Status501NotImplemented,
            type: "https://vorespant.dk/errors/not_implemented");

    private static IResult InviteNotImplemented() =>
        Results.Problem(
            title: "Staff invite not yet implemented.",
            detail: "Blocked by Graph API workforce invite flow — COMP-007 TASK-002.",
            statusCode: StatusCodes.Status501NotImplemented,
            type: "https://vorespant.dk/errors/not_implemented");
}
