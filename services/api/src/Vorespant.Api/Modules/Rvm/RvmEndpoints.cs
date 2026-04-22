using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Api.Auth;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Queries;

namespace Vorespant.Api.Modules.Rvm;

/// <summary>
/// RVM service — active alarms, remote reset (GAP-003 quota), and machine
/// status. Journey JRN-002 — "See alarm → try reset → fall back to service
/// case when quota exhausted".
/// </summary>
/// <remarks>
/// <para>
/// All endpoints require authentication (group-level). The reset endpoint
/// additionally requires the <c>RequireKobmandOrAbove</c> policy — store
/// medarbejdere cannot trigger resets on their own, matching the business
/// rule in the requirements.
/// </para>
/// <para>
/// Error handling runs through <c>GlobalExceptionMiddleware</c>:
/// <c>ValidationException</c> ➜ 400, <c>UnauthorizedAccessException</c> ➜ 401,
/// <c>KeyNotFoundException</c> ➜ 404,
/// <see cref="Vorespant.Domain.Rvm.RvmQuotaExceededException"/> ➜ 429 with
/// the stable error code <c>rvm_quota_exceeded</c>.
/// </para>
/// </remarks>
public static class RvmEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/rvm").WithTags("RVM").RequireAuthorization();

        // GET /api/v1/rvm/alarms?storeId=...&take=50
        group.MapGet("/alarms", ListAlarms)
             .WithName("ListRvmAlarms")
             .Produces<IReadOnlyList<RvmAlarmDto>>();

        // GET /api/v1/rvm/{serial}/status?storeId=...
        group.MapGet("/{serial}/status", GetStatus)
             .WithName("GetRvmStatus")
             .Produces<RvmStatusDto>();

        // POST /api/v1/rvm/{serial}/reset — Købmand+ only
        group.MapPost("/{serial}/reset", ConfirmReset)
             .WithName("ConfirmRvmReset")
             .RequireAuthorization(AuthPolicies.RequireKobmandOrAbove)
             .Produces<RvmResetDto>(StatusCodes.Status201Created)
             .ProducesValidationProblem()
             .ProducesProblem(StatusCodes.Status401Unauthorized)
             .ProducesProblem(StatusCodes.Status403Forbidden)
             .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // GET /api/v1/rvm/resets?storeId=...&windowDays=7
        group.MapGet("/resets", GetResetHistory)
             .WithName("GetRvmResetHistory")
             .Produces<IReadOnlyList<RvmResetDto>>();
    }

    private static async Task<Ok<IReadOnlyList<RvmAlarmDto>>> ListAlarms(
        [FromQuery] Guid storeId,
        [FromQuery] int take,
        IMediator mediator,
        CancellationToken ct)
    {
        var items = await mediator.Send(new ListActiveAlarmsQuery(storeId, take), ct);
        return TypedResults.Ok(items);
    }

    private static async Task<Ok<RvmStatusDto>> GetStatus(
        string serial,
        [FromQuery] Guid storeId,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new GetRvmStatusQuery(storeId, serial), ct);
        return TypedResults.Ok(dto);
    }

    private static async Task<Created<RvmResetDto>> ConfirmReset(
        string serial,
        [FromBody] ConfirmResetRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        var dto = await mediator.Send(new ConfirmRvmResetCommand(
            StoreId: body.StoreId,
            RvmSerial: serial,
            TriggeringAlarmId: body.TriggeringAlarmId,
            ActorUserId: body.ActorUserId,
            ActorRole: body.ActorRole), ct);
        return TypedResults.Created($"/api/v1/rvm/{serial}/resets/{dto.Id}", dto);
    }

    private static async Task<Ok<IReadOnlyList<RvmResetDto>>> GetResetHistory(
        [FromQuery] Guid storeId,
        [FromQuery] int windowDays,
        IMediator mediator,
        CancellationToken ct)
    {
        var items = await mediator.Send(new GetResetHistoryQuery(storeId, windowDays), ct);
        return TypedResults.Ok(items);
    }
}

/// <summary>
/// Request body for <c>POST /api/v1/rvm/{serial}/reset</c>. The serial lives
/// in the route; the body carries the auxiliary context.
/// </summary>
public sealed record ConfirmResetRequest(
    Guid StoreId,
    Guid? TriggeringAlarmId,
    Guid ActorUserId,
    string ActorRole);
