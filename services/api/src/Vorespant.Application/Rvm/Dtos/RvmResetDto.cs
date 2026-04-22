using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Dtos;

/// <summary>
/// API-facing projection of <see cref="RvmReset"/>. Outcome is lowercased
/// for the API vocabulary ("queued" | "success" | "failed"). The mobile
/// app uses this shape on the reset confirmation screen and in the reset
/// history list.
/// </summary>
public sealed record RvmResetDto(
    Guid Id,
    Guid StoreId,
    string RvmSerial,
    Guid? TriggeringAlarmId,
    Guid ActorUserId,
    string ActorRole,
    DateTimeOffset RequestedAt,
    string Outcome,
    DateTimeOffset? CompletedAt,
    string? FailureReason,
    int UsedResetsToday,
    int DailyCap)
{
    /// <summary>Map a domain reset onto the DTO and decorate with the quota state.</summary>
    public static RvmResetDto FromDomain(RvmReset reset, int usedResetsToday, int dailyCap) =>
        new(
            reset.Id,
            reset.StoreId,
            reset.RvmSerial,
            reset.TriggeringAlarmId,
            reset.ActorUserId,
            reset.ActorRole,
            reset.RequestedAt,
            reset.Outcome.ToString().ToLowerInvariant(),
            reset.CompletedAt,
            reset.FailureReason,
            usedResetsToday,
            dailyCap);
}
