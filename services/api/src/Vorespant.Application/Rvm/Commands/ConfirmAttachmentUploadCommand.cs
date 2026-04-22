using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Confirm a client-direct upload: the handler re-validates content-type and
/// actual size from Blob Storage before inserting the attachment row.
/// </summary>
public sealed record ConfirmAttachmentUploadCommand(
    Guid CaseId,
    Guid AttachmentId,
    string BlobContainer,
    string BlobPath,
    string OriginalFileName) : IRequest<ServiceCaseAttachmentDto>;
