using Vorespant.Data.Entities;

namespace Vorespant.Data.Repositories;

/// <summary>
/// Minimal repository contract common to every aggregate-root repository.
/// </summary>
/// <typeparam name="TEntity">The aggregate-root entity type.</typeparam>
/// <remarks>
/// We keep this contract small on purpose — every repository needs it, but
/// concrete repositories expose domain-meaningful methods (e.g.
/// <c>VisitRepository.GetUpcomingForStoreAsync</c>) instead of generic
/// <c>FindByX</c> helpers. If you find yourself wanting
/// <c>GetAll()</c> or <c>UpdateAll()</c>, rethink the query.
/// </remarks>
public interface IRepository<TEntity> where TEntity : DataEntity
{
    /// <summary>Fetches a single entity by id, or <see langword="null"/> if absent or soft-deleted.</summary>
    Task<TEntity?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Inserts a new row, returning the database-generated <see cref="DataEntity.Id"/>.
    /// </summary>
    /// <exception cref="Microsoft.Data.SqlClient.SqlException">
    /// Propagated unchanged on unique-key violation etc. — callers decide how to surface.
    /// </exception>
    Task<Guid> InsertAsync(TEntity entity, CancellationToken ct = default);

    /// <summary>
    /// Marks a row as soft-deleted. Returns <see langword="true"/> if a live
    /// row was tombstoned, <see langword="false"/> if the row was missing or
    /// already deleted.
    /// </summary>
    Task<bool> SoftDeleteAsync(Guid id, CancellationToken ct = default);
}
