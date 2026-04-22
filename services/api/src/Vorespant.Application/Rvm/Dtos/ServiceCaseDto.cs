using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Dtos;

/// <summary>
/// API-facing projection of <see cref="ServiceCase"/>. Status is lowercased
/// for the API vocabulary ("open" | "in-progress" | "escalated" |
/// "resolved" | "closed" | "cancelled").
/// </summary>
public sealed record ServiceCaseDto(
    Guid Id,
    Guid StoreId,
    string RvmSerial,
    string Status,
    string Description,
    Guid OpenedByUserId,
    Guid? AssignedToUserId,
    string? TomraTicketId,
    string? Reason,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt)
{
    /// <summary>Map a domain case onto the DTO.</summary>
    public static ServiceCaseDto FromDomain(ServiceCase @case) =>
        new(
            @case.Id,
            @case.StoreId,
            @case.RvmSerial,
            RenderStatus(@case.Status),
            @case.Description,
            @case.OpenedByUserId,
            @case.AssignedToUserId,
            @case.TomraTicketId,
            @case.Reason,
            @case.OpenedAt,
            @case.ClosedAt);

    private static string RenderStatus(ServiceCaseStatus status) => status switch
    {
        ServiceCaseStatus.InProgress => "in-progress",
        _ => status.ToString().ToLowerInvariant(),
    };
}
