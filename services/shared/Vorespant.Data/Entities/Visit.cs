namespace Vorespant.Data.Entities;

/// <summary>
/// A scheduled or completed pickup visit. Mirrors the <c>vp.Visit</c> table.
/// </summary>
/// <remarks>
/// Visit belongs to the Store aggregate — created by the scheduling engine,
/// mutated by drivers (arrival/departure/status) and by customer-care
/// (reschedule approvals). KPI snapshots aggregate this table by store and
/// by week; the composite index on <c>(StoreId, ScheduledFor)</c> is the
/// primary read path.
/// </remarks>
public sealed record Visit : DataEntity
{
    /// <summary>FK → <c>vp.Store.Id</c>.</summary>
    public Guid StoreId { get; init; }

    /// <summary>
    /// Planned visit start time. Stored UTC; rendered in Europe/Copenhagen
    /// by presentation layers via <c>IClock.CopenhagenTz</c>.
    /// </summary>
    public DateTimeOffset ScheduledFor { get; init; }

    /// <summary>Actual visit start — populated when the driver logs arrival.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>Actual visit end — populated on departure.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>
    /// Visit lifecycle status. Values: <c>scheduled</c>, <c>en-route</c>,
    /// <c>on-site</c>, <c>completed</c>, <c>cancelled</c>, <c>missed</c>.
    /// Enforced by the <c>CK_Visit_Status</c> CHECK constraint.
    /// </summary>
    public string Status { get; init; } = "scheduled";

    /// <summary>Assigned driver (nullable until dispatching).</summary>
    public Guid? DriverUserId { get; init; }

    /// <summary>Sealed bags collected at this visit (informational KPI).</summary>
    public int? CollectedBagsCount { get; init; }

    /// <summary>Free-text note entered by the driver or customer-care.</summary>
    public string? Notes { get; init; }

    /// <summary>
    /// Approval workflow state introduced by V0004. Values:
    /// <c>pending-approval</c> (created &lt; 48h out or over-capacity, awaiting
    /// DRS staff), <c>auto-approved</c> (cleared the business rule), or
    /// <c>approved</c> (DRS staff manually approved a pending request).
    /// <see langword="null"/> on legacy rows created before the workflow
    /// existed — treated as "approved" by the application layer.
    /// </summary>
    /// <remarks>
    /// Constrained by <c>CK_Visit_ApprovalStatus</c>. Partial index
    /// <c>IX_Visit_ApprovalStatus_Pending</c> backs the DRS approval queue.
    /// </remarks>
    public string? ApprovalStatus { get; init; }

    /// <summary>
    /// <c>vp.AppUser.Id</c> of the user who created the visit request. Used to
    /// audit who pressed the button and to attribute notification events.
    /// </summary>
    public Guid? RequestedByUserId { get; init; }

    /// <summary>
    /// UTC timestamp at which the auto-approve business rule cleared the
    /// request. <see langword="null"/> for manual-approval or legacy rows.
    /// </summary>
    public DateTimeOffset? AutoApprovedAt { get; init; }
}
