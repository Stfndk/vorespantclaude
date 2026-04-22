using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Api.Auth;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Queries;

namespace Vorespant.Api.Modules.Cases;

/// <summary>
/// Service cases — the "Sager" surface in the store app. Journey JRN-002 and
/// its sibling JRN-002a "reset failed → service case" fallback. These endpoints
/// let a store user open a case (usually after the RVM reset quota is
/// exhausted), read it, list the cases on their store by tab, and escalate to
/// DRS TSG.
/// </summary>
/// <remarks>
/// <para>
/// All endpoints require auth (group-level <c>RequireAuthorization()</c>).
/// Store-scoped access is enforced inside each handler via
/// <see cref="Vorespant.Application.Ports.IUserContext.CanAccessStore"/>;
/// DRS staff bypass that check inside <see cref="GetServiceCaseByIdQuery"/>.
/// </para>
/// <para>
/// The escalate endpoint requires <c>RequireKobmandOrAbove</c> — the same
/// policy that guards the RVM reset, since escalation is an equally
/// "store-owner-class" action. Plain medarbejdere can read and open cases but
/// cannot push them to TSG on their own.
/// </para>
/// <para>
/// Error handling runs through <c>GlobalExceptionMiddleware</c>:
/// <see cref="FluentValidation.ValidationException"/> ➜ 400,
/// <see cref="UnauthorizedAccessException"/> ➜ 401,
/// <see cref="KeyNotFoundException"/> ➜ 404,
/// <see cref="Vorespant.Domain.Rvm.ServiceCaseStateException"/> ➜ 409 with the
/// stable error code surfaced from the aggregate (e.g.
/// <c>servicecase_invalid_transition_escalate</c>).
/// </para>
/// </remarks>
public static class CasesEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/cases").WithTags("Cases").RequireAuthorization();

        // POST /api/v1/cases — open a service case
        group.MapPost("/", CreateCase)
             .WithName("CreateServiceCase")
             .Produces<ServiceCaseDto>(StatusCodes.Status201Created)
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden);

        // GET /api/v1/cases/{id}
        group.MapGet("/{id:guid}", GetCase)
             .WithName("GetServiceCaseById")
             .Produces<ServiceCaseDto>()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status404NotFound);

        // GET /api/v1/cases?storeId=...&tab=open&take=50
        group.MapGet("/", ListCases)
             .WithName("ListServiceCasesForStore")
             .Produces<IReadOnlyList<ServiceCaseDto>>();

        // POST /api/v1/cases/{id}/escalate — Købmand+ only
        group.MapPost("/{id:guid}/escalate", EscalateCase)
             .WithName("EscalateServiceCase")
             .RequireAuthorization(AuthPolicies.RequireKobmandOrAbove)
             .Produces<ServiceCaseDto>()
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden)
             .ProducesProblem(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);

        // POST /api/v1/cases/{id}/attachments/upload-url
        // POST /api/v1/cases/{id}/attachments/confirm
        // GET  /api/v1/cases/{id}/attachments
        UploadAttachmentEndpoint.Map(group);
    }

    private static async Task<Created<ServiceCaseDto>> CreateCase(
        [FromBody] CreateCaseRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new CreateServiceCaseCommand(
            StoreId: body.StoreId,
            RvmSerial: body.RvmSerial,
            Description: body.Description,
            OpenedByUserId: body.OpenedByUserId,
            ActorRole: body.ActorRole), ct);
        return TypedResults.Created($"/api/v1/cases/{dto.Id}", dto);
    }

    private static async Task<Results<Ok<ServiceCaseDto>, NotFound>> GetCase(
        Guid id, IMediator mediator, CancellationToken ct)
    {
        var dto = await mediator.Send(new GetServiceCaseByIdQuery(id), ct);
        return dto is null ? TypedResults.NotFound() : TypedResults.Ok(dto);
    }

    private static async Task<Ok<IReadOnlyList<ServiceCaseDto>>> ListCases(
        [FromQuery] Guid storeId,
        IMediator mediator,
        CancellationToken ct,
        [FromQuery] string? tab = "open",
        [FromQuery] int take = 50)
    {
        var items = await mediator.Send(
            new ListServiceCasesForStoreQuery(storeId, tab ?? "open", take), ct);
        return TypedResults.Ok(items);
    }

    private static async Task<Ok<ServiceCaseDto>> EscalateCase(
        Guid id,
        [FromBody] EscalateCaseRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new EscalateServiceCaseCommand(
            CaseId: id,
            ActorUserId: body.ActorUserId,
            ActorRole: body.ActorRole,
            Reason: body.Reason), ct);
        return TypedResults.Ok(dto);
    }

    // ---- Request bodies ----

    /// <summary>
    /// Request body for <c>POST /api/v1/cases</c>. The store id is in the body
    /// rather than the route because the "Sager" tab is store-agnostic — the
    /// mobile client posts with whichever store is currently selected.
    /// </summary>
    public sealed record CreateCaseRequest(
        Guid StoreId,
        string RvmSerial,
        string Description,
        Guid OpenedByUserId,
        string? ActorRole);

    /// <summary>
    /// Request body for <c>POST /api/v1/cases/{id}/escalate</c>. Only <c>Reason</c>
    /// is meaningful to the user — actor fields come from the authenticated context
    /// but are carried in the body so handler tests can inject deterministic values.
    /// </summary>
    public sealed record EscalateCaseRequest(
        Guid ActorUserId,
        string ActorRole,
        string? Reason);
}
