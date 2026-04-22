using MediatR;
using Vorespant.Application.Visits.Dtos;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Cancels a non-terminal visit. Terminal — a cancelled visit cannot be
/// reactivated; a new one must be created. Cancellation is allowed from any
/// pre-Completed state (<c>Requested</c>, <c>AutoApproved</c>,
/// <c>PendingApproval</c>, <c>Scheduled</c>).
/// </summary>
/// <param name="VisitId">Visit to cancel.</param>
/// <param name="Reason">Optional free-text cancel reason, surfaced to the store.</param>
public sealed record CancelVisitCommand(
    Guid VisitId,
    string? Reason) : IRequest<VisitDto>;
