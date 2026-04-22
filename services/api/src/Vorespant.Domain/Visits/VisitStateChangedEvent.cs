namespace Vorespant.Domain.Visits;

/// <summary>
/// Outbox-carried event emitted every time a visit transitions state.
/// Consumers: notifications-worker (SMS/email store users), KPI worker
/// (recalculate store throughput), audit log worker.
/// </summary>
/// <remarks>
/// <para>
/// Topic: <c>visit-events</c>. Every state change emits one event — including
/// idempotent re-saves that don't actually transition — so downstream
/// consumers MUST de-duplicate on <c>MessageId</c> (the envelope id).
/// </para>
/// <para>
/// The event intentionally carries both <c>PreviousStatus</c> and
/// <c>NewStatus</c> so subscribers can filter on specific transitions (e.g.
/// "only on Requested→PendingApproval send the staff approval email")
/// without having to reconstruct the prior state themselves.
/// </para>
/// </remarks>
/// <param name="VisitId">Stable id of the visit that changed.</param>
/// <param name="StoreId">Store the visit belongs to — denormalised for consumer routing.</param>
/// <param name="PreviousStatus">Status before the transition. <c>Unknown</c> on the first Create.</param>
/// <param name="NewStatus">Status after the transition.</param>
/// <param name="ScheduledFor">Target visit time — carried so consumers don't re-fetch.</param>
/// <param name="Reason">Human-readable reason, included on cancel/reject events.</param>
/// <param name="ActorUserId">User that caused the transition (or <c>null</c> for system events).</param>
/// <param name="ActorRole">Role of the actor (lowercased persona string) — used by the audit log.</param>
/// <param name="OccurredAt">UTC timestamp at which the transition completed.</param>
public sealed record VisitStateChangedEvent(
    Guid VisitId,
    Guid StoreId,
    VisitDomainStatus PreviousStatus,
    VisitDomainStatus NewStatus,
    DateTimeOffset ScheduledFor,
    string? Reason,
    Guid? ActorUserId,
    string? ActorRole,
    DateTimeOffset OccurredAt);
