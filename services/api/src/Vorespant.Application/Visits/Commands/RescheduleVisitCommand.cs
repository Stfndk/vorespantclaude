using MediatR;
using Vorespant.Application.Visits.Dtos;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Moves a non-terminal visit to a new pickup time. The aggregate returns to
/// Requested; the handler then re-runs GAP-002 against the new date so a
/// previously auto-approved visit can correctly drop into PendingApproval when
/// it's moved inside the 48h window (and vice-versa).
/// </summary>
/// <param name="VisitId">Visit to reschedule.</param>
/// <param name="NewScheduledForUtc">The new pickup time — must be UTC.</param>
/// <param name="Reason">Optional free-text reason stored on the visit.</param>
public sealed record RescheduleVisitCommand(
    Guid VisitId,
    DateTimeOffset NewScheduledForUtc,
    string? Reason) : IRequest<VisitDto>;
