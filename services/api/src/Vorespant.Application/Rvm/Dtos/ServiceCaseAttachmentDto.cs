using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Dtos;

/// <summary>
/// API-facing projection of <see cref="ServiceCaseAttachment"/>.
/// </summary>
public sealed record ServiceCaseAttachmentDto(
    Guid Id,
    Guid ServiceCaseId,
    string BlobContainer,
    string BlobPath,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    Guid UploadedByUserId,
    DateTimeOffset UploadedAt,
    DateTimeOffset? DeletedAt)
{
    public static ServiceCaseAttachmentDto FromDomain(ServiceCaseAttachment attachment) =>
        new(
            attachment.Id,
            attachment.ServiceCaseId,
            attachment.BlobContainer,
            attachment.BlobPath,
            attachment.OriginalFileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.UploadedByUserId,
            attachment.UploadedAt,
            attachment.DeletedAt);
}

/// <summary>
/// Response body for the "issue upload URL" command — contains everything
/// a client needs to upload a single blob directly to storage and then
/// confirm to the API.
/// </summary>
public sealed record AttachmentUploadUrlDto(
    Guid AttachmentId,
    string BlobContainer,
    string BlobPath,
    string ContentType,
    long MaxSizeBytes,
    Uri UploadUrl,
    DateTimeOffset ExpiresAt);
