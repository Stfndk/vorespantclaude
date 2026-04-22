using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Visits.Commands;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Queries;

namespace Vorespant.Api.Modules.Visits;

/// <summary>
/// Vaskepladsbesøg — pickup orders + wash-area visits. Journeys JRN-003/004.
/// Implements GAP-002 auto-approve (&gt;48h + capacity threshold).
/// </summary>
/// <remarks>
/// <para>
/// Every endpoint requires auth (the group-level <c>RequireAuthorization()</c>).
/// Store-scoped authZ is enforced inside each handler via
/// <see cref="Vorespant.Application.Ports.IUserContext.CanAccessStore"/>.
/// </para>
/// <para>
/// Error handling runs through <c>GlobalExceptionMiddleware</c>:
/// <see cref="FluentValidation.ValidationException"/> ➜ 400,
/// <see cref="UnauthorizedAccessException"/> ➜ 401,
/// <see cref="KeyNotFoundException"/> ➜ 404,
/// <see cref="Vorespant.Domain.Visits.VisitStateException"/> ➜ 409.
/// </para>
/// </remarks>
public static class VisitsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/visits").WithTags("Visits").RequireAuthorization();

        // POST /api/v1/visits — request a new visit
        group.MapPost("/", CreateVisit)
             .WithName("CreateVisit")
             .Produces<VisitDto>(StatusCodes.Status201Created)
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden);

        // GET /api/v1/visits/{id}
        group.MapGet("/{id:guid}", GetVisit)
             .WithName("GetVisit")
             .Produces<VisitDto>()
             .ProducesProblem(StatusCodes.Status404NotFound);

        // GET /api/v1/visits?storeId=...&windowDays=30
        group.MapGet("/", ListUpcomingVisits)
             .WithName("ListUpcomingVisits")
             .Produces<IReadOnlyList<VisitDto>>();

        // GET /api/v1/visits/calendar?storeId=...&year=2026&month=4
        group.MapGet("/calendar", GetVisitCalendar)
             .WithName("GetVisitCalendar")
             .Produces<IReadOnlyList<VisitDto>>();

        // PATCH /api/v1/visits/{id}/reschedule
        group.MapPatch("/{id:guid}/reschedule", RescheduleVisit)
             .WithName("RescheduleVisit")
             .Produces<VisitDto>()
             .ProducesProblem(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict)
             .ProducesValidationProblem();

        // POST /api/v1/visits/{id}/cancel
        group.MapPost("/{id:guid}/cancel", CancelVisit)
             .WithName("CancelVisit")
             .Produces<VisitDto>()
             .ProducesProblem(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);

        // POST /api/v1/visits/{id}/approve — DRS staff only
        group.MapPost("/{id:guid}/approve", ApproveVisit)
             .WithName("ApproveVisit")
             .Produces<VisitDto>()
             .ProducesProblem(StatusCodes.Status403Forbidden)
             .ProducesProblem(StatusCodes.Status404NotFound)
             .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Created<VisitDto>> CreateVisit(
        [FromBody] CreateVisitRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new CreateVisitCommand(
            StoreId: body.StoreId,
            ScheduledForUtc: body.ScheduledForUtc,
            RequestedByUserId: body.RequestedByUserId,
            Notes: body.Notes), ct);
        return TypedResults.Created($"/api/v1/visits/{dto.Id}", dto);
    }

    private static async Task<Results<Ok<VisitDto>, NotFound>> GetVisit(
        Guid id, IMediator mediator, CancellationToken ct)
    {
        var dto = await mediator.Send(new GetVisitByIdQuery(id), ct);
        return dto is null ? TypedResults.NotFound() : TypedResults.Ok(dto);
    }

    private static async Task<Ok<IReadOnlyList<VisitDto>>> ListUpcomingVisits(
        [FromQuery] Guid storeId,
        IMediator mediator,
        CancellationToken ct,
        [FromQuery] int windowDays = 30)
    {
        var items = await mediator.Send(new ListUpcomingVisitsForStoreQuery(storeId, windowDays), ct);
        return TypedResults.Ok(items);
    }

    private static async Task<Ok<IReadOnlyList<VisitDto>>> GetVisitCalendar(
        [FromQuery] Guid storeId,
        [FromQuery] int year,
        [FromQuery] int month,
        IMediator mediator,
        CancellationToken ct)
    {
        var items = await mediator.Send(new GetVisitCalendarQuery(storeId, year, month), ct);
        return TypedResults.Ok(items);
    }

    private static async Task<Ok<VisitDto>> RescheduleVisit(
        Guid id,
        [FromBody] RescheduleVisitRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new RescheduleVisitCommand(
            VisitId: id,
            NewScheduledForUtc: body.NewScheduledForUtc,
            Reason: body.Reason), ct);
        return TypedResults.Ok(dto);
    }

    private static async Task<Ok<VisitDto>> CancelVisit(
        Guid id,
        [FromBody] CancelVisitRequest? body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new CancelVisitCommand(
            VisitId: id,
            Reason: body?.Reason), ct);
        return TypedResults.Ok(dto);
    }

    private static async Task<Ok<VisitDto>> ApproveVisit(
        Guid id,
        [FromBody] ApproveVisitRequest? body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new ApproveVisitCommand(
            VisitId: id,
            Reason: body?.Reason), ct);
        return TypedResults.Ok(dto);
    }

    // ---- Request bodies (separate from commands so the wire shape is an API concern) ----

    /// <summary>POST /visits body.</summary>
    public sealed record CreateVisitRequest(
        Guid StoreId,
        DateTimeOffset ScheduledForUtc,
        Guid RequestedByUserId,
        string? Notes);

    /// <summary>PATCH /visits/{id}/reschedule body.</summary>
    public sealed record RescheduleVisitRequest(
        DateTimeOffset NewScheduledForUtc,
        string? Reason);

    /// <summary>POST /visits/{id}/cancel body (optional).</summary>
    public sealed record CancelVisitRequest(string? Reason);

    /// <summary>POST /visits/{id}/approve body (optional).</summary>
    public sealed record ApproveVisitRequest(string? Reason);
}
