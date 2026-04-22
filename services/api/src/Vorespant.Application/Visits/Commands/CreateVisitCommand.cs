using MediatR;
using Vorespant.Application.Visits.Dtos;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Creates a pickup visit for a store. GAP-002 applies — if the request is
/// ≥48 hours in the future AND the target store has capacity on that day,
/// the visit auto-approves; otherwise it lands in PendingApproval for DRS
/// staff to triage via the Approvals module.
/// </summary>
/// <param name="StoreId">Store the visit is for. Must be accessible to the caller.</param>
/// <param name="ScheduledForUtc">Requested pickup time in UTC.</param>
/// <param name="RequestedByUserId">User id pulled from <c>IUserContext</c>.</param>
/// <param name="Notes">Optional free-text note — stored verbatim.</param>
public sealed record CreateVisitCommand(
    Guid StoreId,
    DateTimeOffset ScheduledForUtc,
    Guid RequestedByUserId,
    string? Notes) : IRequest<VisitDto>;
