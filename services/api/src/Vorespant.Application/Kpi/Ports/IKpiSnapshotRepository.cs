using Vorespant.Application.Kpi.Dtos;

namespace Vorespant.Application.Kpi.Ports;

/// <summary>
/// Read port over the <c>vp.KpiSnapshot</c> table. All queries are range-scoped
/// by date and optionally by scope+store. Handlers layer role-based visibility
/// on top — the repository does not enforce authZ.
/// </summary>
public interface IKpiSnapshotRepository
{
    /// <summary>
    /// Loads all snapshots in the closed date range <c>[from, to]</c> (inclusive)
    /// whose <c>Scope</c> matches and whose <c>StoreId</c> is in <paramref name="storeIds"/>.
    /// Returns an empty list when no rows match.
    /// </summary>
    /// <remarks>
    /// Passing an empty <paramref name="storeIds"/> list with <paramref name="scope"/>=<c>store</c>
    /// short-circuits to an empty result without a round-trip — avoids the
    /// pathological <c>IN ()</c> SQL error and the empty-result DB load.
    /// </remarks>
    /// <param name="scope"><c>store</c> or <c>platform</c>.</param>
    /// <param name="storeIds">Store ids to include (ignored when <paramref name="scope"/>=<c>platform</c>).</param>
    /// <param name="fromDate">Inclusive start date.</param>
    /// <param name="toDate">Inclusive end date.</param>
    /// <param name="ct">Cancellation.</param>
    /// <remarks>
    /// Parameters named <c>fromDate</c>/<c>toDate</c> rather than <c>from</c>/<c>to</c>
    /// because CA1716 flags <c>To</c> as a reserved keyword in Visual Basic on
    /// virtual/interface members. The longer names cost nothing and keep the
    /// public contract VB-callable.
    /// </remarks>
    Task<IReadOnlyList<KpiSnapshot>> QueryAsync(
        string scope,
        IReadOnlyCollection<Guid> storeIds,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct);

    /// <summary>
    /// Loads the single most-recent snapshot for each store in the set on or
    /// before <paramref name="onDate"/>. Used by the "compare stores" screen
    /// (SCR-071) where only the latest day matters.
    /// </summary>
    /// <param name="storeIds">Store ids to fetch.</param>
    /// <param name="onDate">Upper bound date.</param>
    /// <param name="ct">Cancellation.</param>
    /// <remarks>
    /// Named <c>onDate</c> instead of <c>on</c> because CA1716 flags <c>On</c>
    /// as a reserved VB keyword on public interface members.
    /// </remarks>
    Task<IReadOnlyList<KpiSnapshot>> GetLatestPerStoreAsync(
        IReadOnlyCollection<Guid> storeIds,
        DateOnly onDate,
        CancellationToken ct);
}
