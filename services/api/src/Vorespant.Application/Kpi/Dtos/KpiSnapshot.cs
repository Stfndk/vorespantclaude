namespace Vorespant.Application.Kpi.Dtos;

/// <summary>
/// A single row from <c>vp.KpiSnapshot</c>. Pre-aggregated by the nightly
/// <c>KpiAggregateJob</c> in COMP-008, read by KPI queries here.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="MetricsJson"/> carries the full per-day metric bag as JSON —
/// schema mirrors the <c>KpiMetrics</c> record for strong-typed consumption.
/// The snapshot is versionless: new metrics can be added without a DB change,
/// and readers that don't know a key simply ignore it.
/// </para>
/// <para>
/// <c>Scope</c> is either <c>platform</c> (country-wide row, <c>StoreId</c>
/// null) or <c>store</c> (per-store row). Region-level KPIs are assembled at
/// query-time by summing the store rows the caller is allowed to see — this
/// keeps the snapshot table narrow and lets us add arbitrary regions/chains
/// (e.g. Distriktchef splits) without a schema change.
/// </para>
/// </remarks>
/// <param name="Id">Snapshot row id.</param>
/// <param name="SnapshotDate">The calendar day (UTC date) the metrics cover.</param>
/// <param name="Scope"><c>platform</c> | <c>store</c>.</param>
/// <param name="StoreId">Store id when <c>Scope</c>=<c>store</c>; <c>null</c> for platform rows.</param>
/// <param name="MetricsJson">Raw JSON document produced by the aggregate job.</param>
/// <param name="CreatedAt">When the snapshot row was created.</param>
public sealed record KpiSnapshot(
    Guid Id,
    DateOnly SnapshotDate,
    string Scope,
    Guid? StoreId,
    string MetricsJson,
    DateTimeOffset CreatedAt);
