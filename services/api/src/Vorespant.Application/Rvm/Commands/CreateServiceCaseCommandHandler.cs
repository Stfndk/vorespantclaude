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
/// Orchestrates CreateServiceCase: authorise the store, open the aggregate,
/// persist, attempt to mirror to Tomra DIS, drain events onto the outbox.
/// </summary>
/// <remarks>
/// <para>
/// DIS mirroring is best-effort. The ticket id is attached if DIS responds
/// synchronously with one; otherwise the case persists without a ticket id
/// and the Tomra Mirror worker (COMP-007) retries later. Either way, the
/// local case is authoritative — we do NOT fail the command when DIS is
/// unreachable.
/// </para>
/// <para>
/// Publishing the event outside the DIS round-trip means subscribers see
/// the case regardless of Tomra's availability; the ticket-mirror worker
/// will replay the ticket attach event when it succeeds.
/// </para>
/// </remarks>
public sealed class CreateServiceCaseCommandHandler : IRequestHandler<CreateServiceCaseCommand, ServiceCaseDto>
{
    public const string RvmEventsTopic = "rvm-events";

    private readonly IServiceCaseRepository _cases;
    private readonly IDisAdapter _dis;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<CreateServiceCaseCommandHandler> _log;

    public CreateServiceCaseCommandHandler(
        IServiceCaseRepository cases,
        IDisAdapter dis,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<CreateServiceCaseCommandHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _dis = dis ?? throw new ArgumentNullException(nameof(dis));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ServiceCaseDto> Handle(CreateServiceCaseCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to open case on store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var nowUtc = _clock.UtcNow;
        var @case = ServiceCase.OpenNew(
            storeId: request.StoreId,
            rvmSerial: request.RvmSerial,
            description: request.Description,
            openedByUserId: request.OpenedByUserId,
            actorRole: request.ActorRole,
            occurredAtUtc: nowUtc);

        // Attempt DIS round-trip BEFORE opening the scope — the ticket id is
        // nice-to-have; we don't want to hold a DB transaction while blocking
        // on an external HTTP call. Failures are logged; the Tomra Mirror worker
        // will re-attach the ticket id asynchronously.
        DisTicketResponse? ticket = null;
        try
        {
            ticket = await _dis.CreateTicketAsync(
                caseId: Guid.Empty, // assigned below post-INSERT
                storeId: request.StoreId,
                rvmSerial: @case.RvmSerial,
                description: @case.Description,
                ct).ConfigureAwait(false);
            if (ticket.TicketId is not null)
            {
                @case.AttachTomraTicket(ticket.TicketId);
            }
            else
            {
                _log.LogWarning(
                    "DIS rejected ticket creation for RVM {Serial}: {Reason}",
                    @case.RvmSerial, ticket.FailureReason);
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex,
                "DIS adapter failed during ticket creation for RVM {Serial}; mirror worker will retry",
                @case.RvmSerial);
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        var id = await _cases.InsertAsync(@case, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        @case.AssignId(id);

        foreach (var evt in @case.DomainEvents)
        {
            var stamped = evt with { CaseId = id };
            await _publisher.EnqueueAsync(
                RvmEventsTopic,
                stamped,
                scope.Connection,
                scope.Transaction,
                ct).ConfigureAwait(false);
        }
        @case.ClearDomainEvents();

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Service case {CaseId} opened for store {StoreId} RVM {Serial} ticket {Ticket}",
            id, request.StoreId, @case.RvmSerial, @case.TomraTicketId ?? "(pending)");

        return ServiceCaseDto.FromDomain(@case);
    }
}
