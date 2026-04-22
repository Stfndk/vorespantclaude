using MediatR;
using Vorespant.Application.Approvals.Dtos;

namespace Vorespant.Application.Approvals.Commands;

/// <summary>
/// Decide a pending approval. The unified shape keeps the two real decisions
/// (approve / reject) on the same mediator request so the handler and the
/// outbox contract are shared. Withdrawals use the dedicated
/// <see cref="WithdrawApprovalCommand"/>.
/// </summary>
public sealed record DecideApprovalCommand(
    Guid ApprovalId,
    ApprovalDecisionKind Decision,
    string? Note) : IRequest<ApprovalDto>;

/// <summary>The two real-world decisions a decider can make.</summary>
public enum ApprovalDecisionKind
{
    Approve,
    Reject,
}

/// <summary>Withdraw a pending approval the caller raised.</summary>
public sealed record WithdrawApprovalCommand(
    Guid ApprovalId,
    string? Note) : IRequest<ApprovalDto>;
