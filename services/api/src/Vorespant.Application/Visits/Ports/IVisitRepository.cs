using System.Data;
using Vorespant.Domain.Visits;

namespace Vorespant.Application.Visits.Ports;

/// <summary>
/// Application-layer port over the shared <c>Vorespant.Data.Repositories.VisitRepository</c>.
/// Hides the persistence entity so handlers work with the domain aggregate only.
/// </summary>
public interface IVisitRepository
{
    /// <summary>Load a single aggregate by id. Returns <c>null</c> if absent or soft-deleted.</summary>
    Task<Visit?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Load every live visit for a store inside the half-open window [from, until).</summary>
    Task<IReadOnlyList<Visit>> GetForStoreByRangeAsync(
        Guid storeId,
        DateTimeOffset fromUtc,
        DateTimeOffset untilUtc,
        CancellationToken ct = default);

    /// <summary>Upcoming live visits for a store within the next <paramref name="windowDays"/> days.</summary>
    Task<IReadOnlyList<Visit>> GetUpcomingForStoreAsync(
        Guid storeId,
        int windowDays,
        CancellationToken ct = default);

    /// <summary>
    /// Count live (non-cancelled) visits for a store on the given day. Used by
    /// the capacity check. <paramref name="dayStartUtc"/> must be the 00:00:00
    /// UTC instant for the calendar day being evaluated.
    /// </summary>
    Task<int> CountForStoreOnDayAsync(Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default);

    /// <summary>Insert an aggregate inside the caller's transaction. Returns the DB-assigned id.</summary>
    Task<Guid> InsertAsync(Visit visit, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default);

    /// <summary>
    /// Update an aggregate inside the caller's transaction. Returns <c>false</c>
    /// on optimistic-concurrency mismatch (stale RowVersion).
    /// </summary>
    Task<bool> UpdateAsync(Visit visit, IDbConnection connection, IDbTransaction transaction, CancellationToken ct = default);
}
