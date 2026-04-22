using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Handler for <see cref="ListServiceCaseAttachmentsQuery"/>. Returns an empty
/// list when the case does not exist so the endpoint can 404 cleanly without
/// leaking a second query round-trip.
/// </summary>
public sealed class ListServiceCaseAttachmentsQueryHandler
    : IRequestHandler<ListServiceCaseAttachmentsQuery, IReadOnlyList<ServiceCaseAttachmentDto>>
{
    private readonly IServiceCaseRepository _cases;
    private readonly IServiceCaseAttachmentRepository _attachments;
    private readonly IUserContext _user;
    private readonly ILogger<ListServiceCaseAttachmentsQueryHandler> _log;

    public ListServiceCaseAttachmentsQueryHandler(
        IServiceCaseRepository cases,
        IServiceCaseAttachmentRepository attachments,
        IUserContext user,
        ILogger<ListServiceCaseAttachmentsQueryHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _attachments = attachments ?? throw new ArgumentNullException(nameof(attachments));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<IReadOnlyList<ServiceCaseAttachmentDto>> Handle(
        ListServiceCaseAttachmentsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var @case = await _cases.GetByIdAsync(request.CaseId, ct).ConfigureAwait(false);
        if (@case is null)
        {
            return Array.Empty<ServiceCaseAttachmentDto>();
        }

        if (!_user.IsDrsStaff && !_user.CanAccessStore(@case.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} tried to list attachments on case {CaseId} without store access",
                _user.UserId, @case.Id);
            throw new UnauthorizedAccessException($"Caller has no access to store {@case.StoreId}.");
        }

        var rows = await _attachments.ListForCaseAsync(@case.Id, ct).ConfigureAwait(false);
        return rows.Select(ServiceCaseAttachmentDto.FromDomain).ToList();
    }
}
