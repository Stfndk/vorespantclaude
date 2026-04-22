using System.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Ports;

/// <summary>
/// Application-layer port over <c>rvm.ServiceCaseAttachment</c>.
/// See V0007 migration for the schema.
/// </summary>
public interface IServiceCaseAttachmentRepository
{
    /// <summary>Load a single attachment by id. Returns <c>null</c> if absent.</summary>
    Task<ServiceCaseAttachment?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>List live (non-deleted) attachments for a case, oldest first.</summary>
    Task<IReadOnlyList<ServiceCaseAttachment>> ListForCaseAsync(Guid serviceCaseId, CancellationToken ct = default);

    /// <summary>
    /// Insert inside a caller-owned transaction. Returns <c>true</c> if a row
    /// was written, <c>false</c> if the blob path already existed (idempotent
    /// confirm retry). Callers treat both outcomes as success.
    /// </summary>
    Task<bool> InsertAsync(
        ServiceCaseAttachment attachment,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>Soft-delete. Returns <c>false</c> if the row is already deleted or missing.</summary>
    Task<bool> SoftDeleteAsync(
        Guid id,
        Guid byUserId,
        DateTimeOffset atUtc,
        CancellationToken ct = default);
}
