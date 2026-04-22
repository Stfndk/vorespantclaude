namespace Vorespant.Domain.Rvm;

/// <summary>
/// A single reset attempt issued against a Tomra RVM. Immutable — creating a
/// reset is an append to the <c>rvm.ResetAttempt</c> table; the outcome is
/// stamped on the same row once DIS acknowledges (or times out).
/// </summary>
public sealed record RvmReset(
    Guid Id,
    Guid StoreId,
    string RvmSerial,
    Guid? TriggeringAlarmId,
    Guid ActorUserId,
    string ActorRole,
    DateTimeOffset RequestedAt,
    RvmResetOutcome Outcome,
    DateTimeOffset? CompletedAt,
    string? FailureReason)
{
    /// <summary>Day (Europe/Copenhagen local) the reset counts against for GAP-003 quota purposes.</summary>
    public DateOnly QuotaDayLocal => DateOnly.FromDateTime(RequestedAt.UtcDateTime); // dispatcher passes a DK-local timestamp
}
