using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Issue a short-lived upload SAS URL for a new attachment on
/// <paramref name="CaseId"/>. The caller must already have access to the
/// case's store. The returned URL is good for 30 minutes by default.
/// </summary>
public sealed record IssueAttachmentUploadUrlCommand(
    Guid CaseId,
    string OriginalFileName,
    string ContentType,
    long SizeBytes) : IRequest<AttachmentUploadUrlDto>;
