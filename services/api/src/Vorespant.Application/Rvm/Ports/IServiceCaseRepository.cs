using System.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Ports;

/// <summary>
/// Application-layer port over <c>rvm.ServiceCase</c>. Hides the persistence
/// entity so handlers work with the domain aggregate only.
/// </summary>
public interface IServiceCaseRepository
{
    /// <summary>Load a single aggregate by id. Returns <c>null</c> if absent.</summary>
    Task<ServiceCase?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// List cases for a store filtered by one of the standard tabs.
    /// <paramref name="statuses"/> may be empty to list all. Ordered by
    /// <c>OpenedAt</c> descending.
    /// </summary>
    Task<IReadOnlyList<ServiceCase>> ListForStoreAsync(
        Guid storeId,
        IReadOnlyCollection<ServiceCaseStatus> statuses,
        int take,
        CancellationToken ct = default);

    /// <summary>
    /// Count live (non-terminal) cases for an RVM serial. Used by the status
    /// endpoint to warn the operator before they open a duplicate case.
    /// </summary>
    Task<int> CountLiveForRvmAsync(string rvmSerial, CancellationToken ct = default);

    /// <summary>Insert an aggregate inside the caller's transaction. Returns the DB-assigned id.</summary>
    /// <remarks>
    /// The parameter is named <c>serviceCase</c> (not <c>@case</c>) because
    /// CA1716 flags <c>case</c> as a reserved keyword in C#/VB/F# on public
    /// interface members. Escaping with <c>@</c> still trips the analyzer; the
    /// descriptive name is the correct fix.
    /// </remarks>
    Task<Guid> InsertAsync(
        ServiceCase serviceCase,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// Update an aggregate inside the caller's transaction. Returns <c>false</c>
    /// on optimistic-concurrency mismatch (stale RowVersion).
    /// </summary>
    /// <remarks>
    /// Same reason as <see cref="InsertAsync"/> — <c>serviceCase</c> over
    /// <c>@case</c> because CA1716 rejects the reserved keyword.
    /// </remarks>
    Task<bool> UpdateAsync(
        ServiceCase serviceCase,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);
}
