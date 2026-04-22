using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Messaging;

namespace Vorespant.Application.Visits.Commands;

/// <summary>
/// Handles <see cref="ApproveVisitCommand"/>. DRS-staff only — flips a
/// PendingApproval visit into AutoApproved with the staff member recorded on
/// the outbox event so the Approvals module can audit who cleared what.
/// </summary>
/// <remarks>
/// <para>
/// The domain transition and persistence layer are the same as the auto-path;
/// the only difference is the <c>ActorRole</c> stamped on the event. Once the
/// aggregate is AutoApproved the downstream scheduler (COMP-008) picks it up
/// the same way it would an auto-cleared visit.
/// </para>
/// </remarks>
public sealed class ApproveVisitCommandHandler : IRequestHandler<ApproveVisitCommand, VisitDto>
{
    private readonly IVisitRepository _visits;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<ApproveVisitCommandHandler> _log;

    public ApproveVisitCommandHandler(
        IVisitRepository visits,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<ApproveVisitCommandHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<VisitDto> Handle(ApproveVisitCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsDrsStaff)
        {
            _log.LogWarning(
                "User {UserId} ({Role}) attempted staff approval on visit {VisitId}",
                _user.UserId, _user.Persona, request.VisitId);
            throw new UnauthorizedAccessException("Only DRS staff may approve visits manually.");
        }

        var visit = await _visits.GetByIdAsync(request.VisitId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Visit {request.VisitId} not found");

        // TryParse result discarded: a non-Guid staff principal falls through
        // to Guid.Empty, which the audit trail records as an unattributed
        // staff action. Discard assignment keeps CA1806 happy.
        _ = Guid.TryParse(_user.UserId, out var staffUserId);
        var nowUtc = _clock.UtcNow;

        visit.ApproveByStaff(
            staffUserId: staffUserId,
            staffRole: _user.Persona,
            reason: request.Reason,
            occurredAtUtc: nowUtc);

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var ok = await _visits.UpdateAsync(visit, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        if (!ok)
        {
            throw new InvalidOperationException("Visit was modified by another caller — please refresh and retry.");
        }

        foreach (var evt in visit.DomainEvents)
        {
            await _publisher.EnqueueAsync(
                CreateVisitCommandHandler.VisitEventsTopic,
                evt,
                scope.Connection,
                scope.Transaction,
                ct).ConfigureAwait(false);
        }
        visit.ClearDomainEvents();

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Visit {VisitId} approved by staff {StaffUserId} ({Role}) — reason: {Reason}",
            visit.Id, staffUserId, _user.Persona, request.Reason ?? "(none)");

        return VisitDto.From(visit);
    }
}
