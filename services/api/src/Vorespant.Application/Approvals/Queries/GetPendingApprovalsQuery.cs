using MediatR;
using Vorespant.Application.Approvals.Dtos;

namespace Vorespant.Application.Approvals.Queries;

/// <summary>
/// List pending approvals the caller can action. Store-scoping comes from the
/// ambient <see cref="IUserContext"/>: DRS workforce see everything, store
/// personas see only their assigned stores.
/// </summary>
/// <param name="Limit">Row cap (1..200). Defaults to 50 when 0 is passed.</param>
public sealed record GetPendingApprovalsQuery(int Limit = 50) : IRequest<ApprovalListDto>;
