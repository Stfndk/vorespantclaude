using MediatR;
using Vorespant.Application.Visits.Dtos;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// DRS-staff-only command — manually clears a visit stuck in PendingApproval.
/// Equivalent to the auto-approve path but with a human actor recorded on the
/// emitted event so the Approvals audit log attributes the decision correctly.
/// </summary>
/// <param name="VisitId">Visit to approve.</param>
/// <param name="Reason">Reason for approving outside GAP-002 — stored for audit.</param>
public sealed record ApproveVisitCommand(
    Guid VisitId,
    string? Reason) : IRequest<VisitDto>;
