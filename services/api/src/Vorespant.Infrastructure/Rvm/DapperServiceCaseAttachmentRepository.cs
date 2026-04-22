using System.Data;
using Dapper;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// Dapper-backed adapter for <see cref="IServiceCaseAttachmentRepository"/>.
/// Targets <c>rvm.ServiceCaseAttachment</c> — see V0007 migration.
/// </summary>
public sealed class DapperServiceCaseAttachmentRepository : IServiceCaseAttachmentRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperServiceCaseAttachmentRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<ServiceCaseAttachment?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<AttachmentRow>(new CommandDefinition(
            "SELECT Id, ServiceCaseId, BlobContainer, BlobPath, OriginalFileName, ContentType, " +
            "SizeBytes, UploadedByUserId, UploadedAt, DeletedAt, DeletedByUserId " +
            "FROM rvm.ServiceCaseAttachment WHERE Id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
        return row is null ? null : Map(row);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ServiceCaseAttachment>> ListForCaseAsync(
        Guid serviceCaseId, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<AttachmentRow>(new CommandDefinition(
            "SELECT Id, ServiceCaseId, BlobContainer, BlobPath, OriginalFileName, ContentType, " +
            "SizeBytes, UploadedByUserId, UploadedAt, DeletedAt, DeletedByUserId " +
            "FROM rvm.ServiceCaseAttachment " +
            "WHERE ServiceCaseId = @serviceCaseId AND DeletedAt IS NULL " +
            "ORDER BY UploadedAt ASC",
            new { serviceCaseId },
            cancellationToken: ct)).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> InsertAsync(
        ServiceCaseAttachment attachment,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        // Idempotent insert: the UQ_ServiceCaseAttachment_BlobPath unique
        // constraint protects against a duplicate confirm. Silently treat
        // duplicates as no-ops so retries succeed.
        const string sql = @"
IF NOT EXISTS (
    SELECT 1 FROM rvm.ServiceCaseAttachment
    WHERE BlobContainer = @BlobContainer AND BlobPath = @BlobPath
)
BEGIN
    INSERT INTO rvm.ServiceCaseAttachment
        (Id, ServiceCaseId, BlobContainer, BlobPath, OriginalFileName, ContentType,
         SizeBytes, UploadedByUserId, UploadedAt, DeletedAt, DeletedByUserId)
    VALUES
        (@Id, @ServiceCaseId, @BlobContainer, @BlobPath, @OriginalFileName, @ContentType,
         @SizeBytes, @UploadedByUserId, @UploadedAt, NULL, NULL);
    SELECT 1;
END
ELSE
    SELECT 0;";

        var cmd = new CommandDefinition(sql, new
        {
            attachment.Id,
            attachment.ServiceCaseId,
            attachment.BlobContainer,
            attachment.BlobPath,
            attachment.OriginalFileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.UploadedByUserId,
            attachment.UploadedAt,
        }, transaction, cancellationToken: ct);

        var wrote = await connection.ExecuteScalarAsync<int>(cmd).ConfigureAwait(false);
        return wrote == 1;
    }

    /// <inheritdoc />
    public async Task<bool> SoftDeleteAsync(
        Guid id,
        Guid byUserId,
        DateTimeOffset atUtc,
        CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        const string sql = @"
UPDATE rvm.ServiceCaseAttachment
   SET DeletedAt       = @atUtc,
       DeletedByUserId = @byUserId
 WHERE Id = @id AND DeletedAt IS NULL;";

        var rows = await conn.ExecuteAsync(new CommandDefinition(
            sql, new { id, byUserId, atUtc }, cancellationToken: ct))
            .ConfigureAwait(false);
        return rows == 1;
    }

    private static ServiceCaseAttachment Map(AttachmentRow r) => ServiceCaseAttachment.Rehydrate(
        id: r.Id,
        serviceCaseId: r.ServiceCaseId,
        blobContainer: r.BlobContainer,
        blobPath: r.BlobPath,
        originalFileName: r.OriginalFileName,
        contentType: r.ContentType,
        sizeBytes: r.SizeBytes,
        uploadedByUserId: r.UploadedByUserId,
        uploadedAt: r.UploadedAt,
        deletedAt: r.DeletedAt,
        deletedByUserId: r.DeletedByUserId);

    private sealed class AttachmentRow
    {
        public Guid Id { get; set; }
        public Guid ServiceCaseId { get; set; }
        public string BlobContainer { get; set; } = string.Empty;
        public string BlobPath { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public Guid UploadedByUserId { get; set; }
        public DateTimeOffset UploadedAt { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public Guid? DeletedByUserId { get; set; }
    }
}
