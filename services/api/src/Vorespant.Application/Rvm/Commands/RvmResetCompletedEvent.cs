using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Outbox payload raised after a reset attempt completes — success or
/// failure. Drained onto the <c>rvm-events</c> Service Bus topic.
/// Subscribers: notifications worker (store push), KPI aggregator
/// (GAP-003 reporting), Tomra mirror worker (ticket sync for failures).
/// </summary>
public sealed record RvmResetCompletedEvent(
    Guid ResetId,
    Guid StoreId,
    string RvmSerial,
    Guid? TriggeringAlarmId,
    Guid ActorUserId,
    string ActorRole,
    RvmResetOutcome Outcome,
    int UsedResetsToday,
    int DailyCap,
    string? FailureReason,
    DateTimeOffset OccurredAt);
