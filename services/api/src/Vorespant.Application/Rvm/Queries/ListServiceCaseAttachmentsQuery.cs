using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Fetch the live attachments for a case, oldest-first. Read authorisation
/// mirrors <c>GetServiceCaseByIdQuery</c>.
/// </summary>
public sealed record ListServiceCaseAttachmentsQuery(Guid CaseId)
    : IRequest<IReadOnlyList<ServiceCaseAttachmentDto>>;
