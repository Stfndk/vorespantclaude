using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Dtos;

/// <summary>
/// API-facing projection of <see cref="RvmAlarm"/>. Exposed through
/// <c>GET /api/v1/rvm/alarms</c>; severity is rendered in the stable
/// lowercase API vocabulary ("p1" | "p2" | "p3"). Cleared alarms surface
/// with <see cref="ClearedAt"/> populated; the list endpoint filters these
/// out by default.
/// </summary>
/// <param name="Id">Surrogate id.</param>
/// <param name="StoreId">Owning store id.</param>
/// <param name="RvmSerial">Machine serial this alarm fired on.</param>
/// <param name="AlarmCode">Tomra alarm code (free-text).</param>
/// <param name="Severity">Lowercased severity for the API contract.</param>
/// <param name="OccurredAt">When the alarm was raised (UTC).</param>
/// <param name="ClearedAt">When the alarm was cleared (UTC). Null while active.</param>
/// <param name="Description">Human-readable description supplied by DIS.</param>
public sealed record RvmAlarmDto(
    Guid Id,
    Guid StoreId,
    string RvmSerial,
    string AlarmCode,
    string Severity,
    DateTimeOffset OccurredAt,
    DateTimeOffset? ClearedAt,
    string? Description)
{
    /// <summary>Map a domain alarm onto the DTO, lowercasing the severity enum.</summary>
    public static RvmAlarmDto FromDomain(RvmAlarm alarm) =>
        new(
            alarm.Id,
            alarm.StoreId,
            alarm.RvmSerial,
            alarm.AlarmCode,
            alarm.SeverityApi,
            alarm.OccurredAt,
            alarm.ClearedAt,
            alarm.Description);
}
