using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports; // IUnitOfWork
using Vorespant.Common;
using Vorespant.Domain.Rvm;
using Vorespant.Messaging;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Orchestrates case escalation: load the aggregate, transition it, persist
/// with optimistic concurrency, drain events to the outbox.
/// </summary>
public sealed class EscalateServiceCaseCommandHandler : IRequestHandler<EscalateServiceCaseCommand, ServiceCaseDto>
{
    public const string RvmEventsTopic = "rvm-events";

    private readonly IServiceCaseRepository _cases;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<EscalateServiceCaseCommandHandler> _log;

    public EscalateServiceCaseCommandHandler(
        IServiceCaseRepository cases,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<EscalateServiceCaseCommandHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ServiceCaseDto> Handle(EscalateServiceCaseCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var @case = await _cases.GetByIdAsync(request.CaseId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Service case {request.CaseId} not found");

        // AuthZ — only DRS staff OR users with access to the owning store may escalate.
        // The endpoint policy is the first line of defence; this is belt-and-braces.
        if (!_user.IsDrsStaff && !_user.CanAccessStore(@case.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} tried to escalate case {CaseId} without access",
                _user.UserId, @case.Id);
            throw new UnauthorizedAccessException($"Caller cannot act on case {request.CaseId}");
        }

        var nowUtc = _clock.UtcNow;
        @case.Escalate(request.ActorUserId, request.ActorRole, request.Reason, nowUtc);

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var updated = await _cases.UpdateAsync(@case, scope.Connection, scope.Transaction, ct)
            .ConfigureAwait(false);
        if (!updated)
        {
            throw new InvalidOperationException(
                $"Optimistic-concurrency conflict updating case {request.CaseId}; reload and retry");
        }

        foreach (var evt in @case.DomainEvents)
        {
            await _publisher.EnqueueAsync(
                RvmEventsTopic,
                evt,
                scope.Connection,
                scope.Transaction,
                ct).ConfigureAwait(false);
        }
        @case.ClearDomainEvents();

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Service case {CaseId} escalated by {UserId} (role {Role})",
            request.CaseId, request.ActorUserId, request.ActorRole);

        return ServiceCaseDto.FromDomain(@case);
    }
}
