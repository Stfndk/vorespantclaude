namespace Vorespant.Domain.Rvm;

/// <summary>
/// Emitted whenever a <see cref="ServiceCase"/> changes state. Drained onto
/// the <c>rvm-events</c> Service Bus topic via the transactional outbox so
/// subscribers (notifications worker, Tomra ticket-mirror worker, KPI
/// aggregator) see every transition.
/// </summary>
public sealed record ServiceCaseStateChangedEvent(
    Guid CaseId,
    Guid StoreId,
    string RvmSerial,
    ServiceCaseStatus PreviousStatus,
    ServiceCaseStatus NewStatus,
    string? TomraTicketId,
    string? Reason,
    Guid? ActorUserId,
    string? ActorRole,
    DateTimeOffset OccurredAt);
