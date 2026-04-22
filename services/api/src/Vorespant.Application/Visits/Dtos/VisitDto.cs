using Vorespant.Domain.Visits;

namespace Vorespant.Application.Visits.Dtos;

/// <summary>
/// Read-model projection of a <see cref="Visit"/> — the exact shape returned
/// by GET endpoints. Lives in Application so the API can serialise it
/// directly without introducing a third mapping step.
/// </summary>
/// <param name="Id">Visit id.</param>
/// <param name="StoreId">Owning store.</param>
/// <param name="ScheduledFor">Target pickup time, UTC.</param>
/// <param name="Status">Current domain status (lowercase string for the API contract).</param>
/// <param name="RequestedByUserId">Who pressed request.</param>
/// <param name="Notes">Optional free-text note.</param>
/// <param name="AutoApprovedAt">UTC timestamp when the auto-approve rule cleared the visit, or null.</param>
public sealed record VisitDto(
    Guid Id,
    Guid StoreId,
    DateTimeOffset ScheduledFor,
    string Status,
    Guid RequestedByUserId,
    string? Notes,
    DateTimeOffset? AutoApprovedAt)
{
    public static VisitDto From(Visit v) => new(
        Id: v.Id,
        StoreId: v.StoreId,
        ScheduledFor: v.ScheduledFor,
        Status: v.Status.ToString().ToLowerInvariant(),
        RequestedByUserId: v.RequestedByUserId,
        Notes: v.Notes,
        AutoApprovedAt: v.AutoApprovedAt);
}
