namespace Vorespant.Domain.Rvm;

/// <summary>
/// A single file bound to a <see cref="ServiceCase"/> — typically a photo of
/// a jammed bottle or a PDF of a Tomra error printout. Lives in
/// <c>rvm.ServiceCaseAttachment</c> (see V0007 migration).
/// </summary>
/// <remarks>
/// <para>
/// The aggregate is intentionally thin. Upload goes: API issues a SAS, client
/// uploads directly to Blob Storage, client calls confirmation endpoint which
/// checks size + MIME against <c>StorageOptions</c> and inserts one of these
/// rows. Deletion is soft so audit queries always see the full history.
/// </para>
/// <para>
/// The <see cref="Id"/> is assigned client-side (the same id is used as
/// <see cref="BlobPath"/>'s filename stem) so the confirmation step can be
/// idempotent: calling it twice with the same id results in one row.
/// </para>
/// </remarks>
public sealed class ServiceCaseAttachment
{
    /// <summary>Primary key. Mirrors the filename stem inside <see cref="BlobPath"/>.</summary>
    public Guid Id { get; }

    /// <summary>Parent service case this attachment is bound to.</summary>
    public Guid ServiceCaseId { get; }

    /// <summary>Blob container name. Today always <c>attachments</c>.</summary>
    public string BlobContainer { get; }

    /// <summary>Path inside the container, e.g. <c>&lt;case-id&gt;/&lt;attachment-id&gt;.jpg</c>.</summary>
    public string BlobPath { get; }

    /// <summary>Original filename reported by the client. Sanitised but preserved for audit.</summary>
    public string OriginalFileName { get; }

    /// <summary>MIME type; must be one of <c>StorageOptions.AllowedAttachmentContentTypes</c>.</summary>
    public string ContentType { get; }

    /// <summary>File size in bytes. Validated &gt; 0 and &lt;= 20 MB.</summary>
    public long SizeBytes { get; }

    /// <summary>User id that confirmed the upload. Taken from the auth context.</summary>
    public Guid UploadedByUserId { get; }

    /// <summary>UTC timestamp the confirmation row was written.</summary>
    public DateTimeOffset UploadedAt { get; }

    /// <summary>UTC timestamp of soft-delete, or <c>null</c> if still live.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>User id that performed the soft-delete, or <c>null</c>.</summary>
    public Guid? DeletedByUserId { get; private set; }

    private ServiceCaseAttachment(
        Guid id,
        Guid serviceCaseId,
        string blobContainer,
        string blobPath,
        string originalFileName,
        string contentType,
        long sizeBytes,
        Guid uploadedByUserId,
        DateTimeOffset uploadedAt,
        DateTimeOffset? deletedAt,
        Guid? deletedByUserId)
    {
        Id = id;
        ServiceCaseId = serviceCaseId;
        BlobContainer = blobContainer;
        BlobPath = blobPath;
        OriginalFileName = originalFileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        UploadedByUserId = uploadedByUserId;
        UploadedAt = uploadedAt;
        DeletedAt = deletedAt;
        DeletedByUserId = deletedByUserId;
    }

    /// <summary>Factory used by confirmation handlers. Validates invariants.</summary>
    public static ServiceCaseAttachment Confirm(
        Guid id,
        Guid serviceCaseId,
        string blobContainer,
        string blobPath,
        string originalFileName,
        string contentType,
        long sizeBytes,
        Guid uploadedByUserId,
        DateTimeOffset uploadedAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Attachment id required.", nameof(id));
        if (serviceCaseId == Guid.Empty) throw new ArgumentException("Service case id required.", nameof(serviceCaseId));
        if (string.IsNullOrWhiteSpace(blobContainer)) throw new ArgumentException("Container required.", nameof(blobContainer));
        if (string.IsNullOrWhiteSpace(blobPath)) throw new ArgumentException("Blob path required.", nameof(blobPath));
        if (string.IsNullOrWhiteSpace(originalFileName)) throw new ArgumentException("Original file name required.", nameof(originalFileName));
        if (string.IsNullOrWhiteSpace(contentType)) throw new ArgumentException("Content type required.", nameof(contentType));
        if (sizeBytes <= 0) throw new ArgumentOutOfRangeException(nameof(sizeBytes), "Size must be positive.");
        if (uploadedByUserId == Guid.Empty) throw new ArgumentException("Uploader id required.", nameof(uploadedByUserId));

        return new ServiceCaseAttachment(
            id, serviceCaseId, blobContainer, blobPath, originalFileName,
            contentType, sizeBytes, uploadedByUserId, uploadedAt,
            deletedAt: null, deletedByUserId: null);
    }

    /// <summary>Soft-delete the attachment. Subsequent audit queries still see the row.</summary>
    public void SoftDelete(Guid byUserId, DateTimeOffset atUtc)
    {
        if (DeletedAt is not null) return; // idempotent
        DeletedByUserId = byUserId;
        DeletedAt = atUtc;
    }

    /// <summary>Rehydrate from a persistence row — repository use only.</summary>
    public static ServiceCaseAttachment Rehydrate(
        Guid id,
        Guid serviceCaseId,
        string blobContainer,
        string blobPath,
        string originalFileName,
        string contentType,
        long sizeBytes,
        Guid uploadedByUserId,
        DateTimeOffset uploadedAt,
        DateTimeOffset? deletedAt,
        Guid? deletedByUserId)
        => new(id, serviceCaseId, blobContainer, blobPath, originalFileName,
               contentType, sizeBytes, uploadedByUserId, uploadedAt,
               deletedAt, deletedByUserId);
}
