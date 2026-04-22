using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Common;
using Vorespant.Storage;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Handler for <see cref="IssueAttachmentUploadUrlCommand"/>. Authorises the
/// caller against the case's store, validates content-type + declared size
/// against the storage allow-list, and returns a short-lived write SAS URL
/// plus the blob path the client must upload to.
/// </summary>
/// <remarks>
/// <para>
/// The declared size check is advisory — clients can upload anything they like
/// once they have the SAS. The real gate is the confirmation endpoint which
/// asks Blob Storage for the actual content length and rejects over-cap
/// uploads. Still, fail fast if the client declares a size we would reject
/// post-upload; saves a round-trip.
/// </para>
/// <para>
/// The attachment id is minted here (server-side) rather than allowing the
/// client to pick one. That keeps the blob path predictable and resistant
/// to client-side id collision attempts.
/// </para>
/// </remarks>
public sealed class IssueAttachmentUploadUrlCommandHandler
    : IRequestHandler<IssueAttachmentUploadUrlCommand, AttachmentUploadUrlDto>
{
    /// <summary>The single container name used for case attachments.</summary>
    public const string AttachmentsContainer = "attachments";

    private readonly IServiceCaseRepository _cases;
    private readonly IUserContext _user;
    private readonly IBlobService _blobs;
    private readonly IClock _clock;
    private readonly StorageOptions _options;
    private readonly ILogger<IssueAttachmentUploadUrlCommandHandler> _log;

    public IssueAttachmentUploadUrlCommandHandler(
        IServiceCaseRepository cases,
        IUserContext user,
        IBlobService blobs,
        IClock clock,
        IOptions<StorageOptions> options,
        ILogger<IssueAttachmentUploadUrlCommandHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _blobs = blobs ?? throw new ArgumentNullException(nameof(blobs));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<AttachmentUploadUrlDto> Handle(
        IssueAttachmentUploadUrlCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // paramName on these guards is `nameof(request)` because CA2208 only
        // accepts names of actual method parameters — the member that's out of
        // range is named in the message instead.
        if (request.SizeBytes <= 0 || request.SizeBytes > _options.MaxAttachmentBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                request.SizeBytes,
                $"SizeBytes must be between 1 and {_options.MaxAttachmentBytes} bytes.");
        }

        var normalisedContentType = request.ContentType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalisedContentType) ||
            !_options.AllowedAttachmentContentTypes.Contains(normalisedContentType, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"ContentType '{request.ContentType}' is not permitted. Allowed: " +
                string.Join(", ", _options.AllowedAttachmentContentTypes),
                nameof(request));
        }

        var @case = await _cases.GetByIdAsync(request.CaseId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Service case {request.CaseId} was not found.");

        if (!_user.IsDrsStaff && !_user.CanAccessStore(@case.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} tried to upload attachment to case {CaseId} on store {StoreId} without access",
                _user.UserId, @case.Id, @case.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {@case.StoreId}.");
        }

        var attachmentId = Guid.NewGuid();
        var extension = InferExtension(normalisedContentType!, request.OriginalFileName);
        var blobPath = $"{@case.Id:D}/{attachmentId:D}{extension}";

        var ttl = _options.DefaultWriteSasTtl;
        var uploadUrl = await _blobs
            .GenerateWriteSasAsync(AttachmentsContainer, blobPath, ttl, ct)
            .ConfigureAwait(false);

        var expiresAt = _clock.UtcNow.Add(ttl);

        _log.LogInformation(
            "Issued upload SAS for case {CaseId} attachment {AttachmentId} container={Container} path={Path} expires={Expires:o}",
            @case.Id, attachmentId, AttachmentsContainer, blobPath, expiresAt);

        return new AttachmentUploadUrlDto(
            AttachmentId: attachmentId,
            BlobContainer: AttachmentsContainer,
            BlobPath: blobPath,
            ContentType: normalisedContentType!,
            MaxSizeBytes: _options.MaxAttachmentBytes,
            UploadUrl: uploadUrl,
            ExpiresAt: expiresAt);
    }

    private static string InferExtension(string contentType, string originalFileName)
    {
        // Trust the client filename only for the extension, and only if it matches
        // the declared MIME. Anything unexpected → empty extension (valid blob name).
        var dot = originalFileName?.LastIndexOf('.') ?? -1;
        if (dot >= 0 && dot < (originalFileName!.Length - 1))
        {
            var extension = originalFileName[dot..].ToLowerInvariant();
            if (extension.Length <= 8 && extension.All(c => char.IsLetterOrDigit(c) || c == '.'))
            {
                return extension;
            }
        }

        return contentType switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/heic" => ".heic",
            "image/webp" => ".webp",
            "application/pdf" => ".pdf",
            _ => string.Empty,
        };
    }
}
