using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports; // IUnitOfWork — shared across modules
using Vorespant.Common;
using Vorespant.Domain.Rvm;
using Vorespant.Storage;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Handler for <see cref="ConfirmAttachmentUploadCommand"/>. Asks storage for
/// the real size + content-type of the blob the client uploaded, validates
/// both against <see cref="StorageOptions"/>, and persists the attachment row.
/// </summary>
/// <remarks>
/// <para>
/// If the client uploaded nothing, uploaded too large a file, or swapped the
/// MIME at upload time, we delete the orphan blob and throw — the case keeps
/// a clean attachment list. The confirm call is safe to retry: a duplicate
/// confirm (same blob path) is idempotent (repository returns <c>false</c>
/// from insert).
/// </para>
/// </remarks>
public sealed class ConfirmAttachmentUploadCommandHandler
    : IRequestHandler<ConfirmAttachmentUploadCommand, ServiceCaseAttachmentDto>
{
    private readonly IServiceCaseRepository _cases;
    private readonly IServiceCaseAttachmentRepository _attachments;
    private readonly IUserContext _user;
    private readonly IBlobService _blobs;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;
    private readonly StorageOptions _options;
    private readonly ILogger<ConfirmAttachmentUploadCommandHandler> _log;

    public ConfirmAttachmentUploadCommandHandler(
        IServiceCaseRepository cases,
        IServiceCaseAttachmentRepository attachments,
        IUserContext user,
        IBlobService blobs,
        IUnitOfWork uow,
        IClock clock,
        IOptions<StorageOptions> options,
        ILogger<ConfirmAttachmentUploadCommandHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _attachments = attachments ?? throw new ArgumentNullException(nameof(attachments));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _blobs = blobs ?? throw new ArgumentNullException(nameof(blobs));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ServiceCaseAttachmentDto> Handle(
        ConfirmAttachmentUploadCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var @case = await _cases.GetByIdAsync(request.CaseId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Service case {request.CaseId} was not found.");

        if (!_user.IsDrsStaff && !_user.CanAccessStore(@case.StoreId.ToString()))
        {
            throw new UnauthorizedAccessException($"Caller has no access to store {@case.StoreId}.");
        }

        // paramName on every guard below is `nameof(request)` — CA2208 only
        // accepts names of real method parameters, so the offending property
        // is named in the message text instead.
        if (request.BlobContainer != IssueAttachmentUploadUrlCommandHandler.AttachmentsContainer)
        {
            throw new ArgumentException(
                $"BlobContainer '{request.BlobContainer}' is not the attachments container.",
                nameof(request));
        }

        // Enforce that the blob path the client is confirming actually belongs
        // to this case — without this check a user with rights on case A could
        // confirm a blob that logically belongs to case B.
        var expectedPrefix = $"{@case.Id:D}/";
        if (!request.BlobPath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"BlobPath must start with '{expectedPrefix}'.",
                nameof(request));
        }

        var props = await _blobs
            .GetPropertiesAsync(request.BlobContainer, request.BlobPath, ct)
            .ConfigureAwait(false);

        if (props is null)
        {
            throw new KeyNotFoundException(
                $"No blob at {request.BlobContainer}/{request.BlobPath} — upload did not reach storage.");
        }

        if (props.SizeBytes <= 0 || props.SizeBytes > _options.MaxAttachmentBytes)
        {
            // Delete the rogue blob so the container stays tidy — best-effort.
            await SafeDeleteAsync(request.BlobContainer, request.BlobPath, ct).ConfigureAwait(false);
            throw new ArgumentOutOfRangeException(
                nameof(request),
                props.SizeBytes,
                $"Uploaded blob at BlobPath is {props.SizeBytes} bytes; limit is {_options.MaxAttachmentBytes}.");
        }

        var normalisedContentType = props.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!_options.AllowedAttachmentContentTypes.Contains(normalisedContentType, StringComparer.OrdinalIgnoreCase))
        {
            await SafeDeleteAsync(request.BlobContainer, request.BlobPath, ct).ConfigureAwait(false);
            throw new ArgumentException(
                $"Uploaded blob at BlobPath has content-type '{props.ContentType}' which is not permitted.",
                nameof(request));
        }

        var uploadedAt = _clock.UtcNow;
        var attachment = ServiceCaseAttachment.Confirm(
            id: request.AttachmentId,
            serviceCaseId: @case.Id,
            blobContainer: request.BlobContainer,
            blobPath: request.BlobPath,
            originalFileName: SanitiseFileName(request.OriginalFileName),
            contentType: normalisedContentType,
            sizeBytes: props.SizeBytes,
            uploadedByUserId: Guid.TryParse(_user.UserId, out var userId) ? userId : Guid.Empty,
            uploadedAt: uploadedAt);

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);
        var inserted = await _attachments
            .InsertAsync(attachment, scope.Connection, scope.Transaction, ct)
            .ConfigureAwait(false);
        await scope.CommitAsync(ct).ConfigureAwait(false);

        if (inserted)
        {
            _log.LogInformation(
                "Attachment {AttachmentId} ({Size} bytes, {ContentType}) confirmed for case {CaseId}",
                attachment.Id, attachment.SizeBytes, attachment.ContentType, @case.Id);
        }
        else
        {
            _log.LogInformation(
                "Attachment {AttachmentId} confirm was a no-op (already recorded) for case {CaseId}",
                attachment.Id, @case.Id);
        }

        return ServiceCaseAttachmentDto.FromDomain(attachment);
    }

    private async Task SafeDeleteAsync(string container, string blobPath, CancellationToken ct)
    {
        try
        {
            await _blobs.DeleteAsync(container, blobPath, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Failed to delete rogue blob {Container}/{Path}", container, blobPath);
        }
    }

    private static string SanitiseFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return "upload";
        // Strip any directory components the client may have sent.
        var bare = fileName.Replace('\\', '/').Split('/').Last();
        // Trim to a reasonable length.
        return bare.Length > 256 ? bare[..256] : bare;
    }
}
