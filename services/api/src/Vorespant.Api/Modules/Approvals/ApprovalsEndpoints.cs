using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Api.Auth;
using Vorespant.Application.Approvals.Commands;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Application.Approvals.Queries;

namespace Vorespant.Api.Modules.Approvals;

/// <summary>
/// Approvals endpoints — GAP-001 ±10% deposit-deviation approvals plus the
/// generic købmand-level approval queue. Journey JRN-007.
/// </summary>
/// <remarks>
/// Read (<c>/pending</c>) is open to any authenticated store user in their own
/// store scope — store staff need to see what they've raised, købmand needs to
/// see the decision queue, DRS staff see everything. Decisions
/// (<c>/approve</c>, <c>/reject</c>) are gated on
/// <see cref="AuthPolicies.RequireKobmandOrAbove"/>. Withdraw is scoped to the
/// original raiser inside the handler.
/// </remarks>
public static class ApprovalsEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/approvals").WithTags("Approvals").RequireAuthorization();

        group.MapGet("/pending", GetPendingAsync)
            .WithName("GetPendingApprovals");

        group.MapPost("/{id:guid}/approve", ApproveAsync)
            .RequireAuthorization(AuthPolicies.RequireKobmandOrAbove)
            .WithName("ApproveApproval");

        group.MapPost("/{id:guid}/reject", RejectAsync)
            .RequireAuthorization(AuthPolicies.RequireKobmandOrAbove)
            .WithName("RejectApproval");

        group.MapPost("/{id:guid}/withdraw", WithdrawAsync)
            .WithName("WithdrawApproval");
    }

    private static async Task<Ok<ApprovalListDto>> GetPendingAsync(
        [FromServices] IMediator mediator,
        [FromQuery] int? limit,
        CancellationToken ct)
    {
        var result = await mediator.Send(new GetPendingApprovalsQuery(limit ?? 50), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<ApprovalDto>> ApproveAsync(
        Guid id,
        [FromBody] DecisionBody? body,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var result = await mediator.Send(
            new DecideApprovalCommand(id, ApprovalDecisionKind.Approve, body?.Note), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<ApprovalDto>> RejectAsync(
        Guid id,
        [FromBody] DecisionBody? body,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var result = await mediator.Send(
            new DecideApprovalCommand(id, ApprovalDecisionKind.Reject, body?.Note), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<ApprovalDto>> WithdrawAsync(
        Guid id,
        [FromBody] DecisionBody? body,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var result = await mediator.Send(
            new WithdrawApprovalCommand(id, body?.Note), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    /// <summary>Body for /approve, /reject, /withdraw — an optional decision note.</summary>
    public sealed record DecisionBody(string? Note);
}
