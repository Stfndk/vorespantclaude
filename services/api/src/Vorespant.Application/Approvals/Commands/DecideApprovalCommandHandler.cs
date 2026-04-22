using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain.Approvals;
using Vorespant.Messaging;

namespace Vorespant.Application.Approvals.Commands;

/// <summary>
/// Handles <see cref="DecideApprovalCommand"/>. Enforces købmand-or-above
/// authorisation, loads the aggregate, transitions it, and persists the
/// decision together with an outbox event inside a single SQL transaction.
/// </summary>
/// <remarks>
/// The topic name is a constant so the notifications worker (COMP-006) and
/// any future domain consumers can subscribe without re-deriving it.
/// </remarks>
public sealed class DecideApprovalCommandHandler : IRequestHandler<DecideApprovalCommand, ApprovalDto>
{
    /// <summary>Service Bus topic the approval outbox dispatcher will publish to.</summary>
    public const string ApprovalEventsTopic = "approval-events";

    private readonly IApprovalRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<DecideApprovalCommandHandler> _log;

    public DecideApprovalCommandHandler(
        IApprovalRepository repo,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<DecideApprovalCommandHandler> log)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ApprovalDto> Handle(DecideApprovalCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        // Decision = act on someone else's store request. Købmand-or-above.
        // DRS staff pass via IsDrsStaff; store-side the minimum is Kobmand.
        if (!CanDecide(_user))
        {
            throw new UnauthorizedAccessException("Caller lacks købmand-or-above privilege.");
        }

        var aggregate = await _repo.GetAsync(request.ApprovalId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Approval {request.ApprovalId} not found.");

        // Store-scoped authZ — a DRS staff member with the wildcard still
        // passes because CanAccessStore returns true for them.
        if (!_user.CanAccessStore(aggregate.StoreId))
        {
            _log.LogWarning(
                "Caller {UserId} attempted to decide approval {ApprovalId} scoped to store {StoreId} outside their access set",
                _user.UserId, aggregate.Id, aggregate.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {aggregate.StoreId}.");
        }

        switch (request.Decision)
        {
            case ApprovalDecisionKind.Approve:
                aggregate.Approve(_user.UserId, request.Note, _clock);
                break;
            case ApprovalDecisionKind.Reject:
                aggregate.Reject(_user.UserId, request.Note, _clock);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), $"Unknown decision {request.Decision}.");
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        await _repo.UpdateDecisionAsync(aggregate, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);

        foreach (var evt in aggregate.DrainEvents())
        {
            await _publisher.EnqueueAsync(
                ApprovalEventsTopic, evt,
                scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        }

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Approval {ApprovalId} {Decision} by {UserId} for store {StoreId}",
            aggregate.Id, request.Decision, _user.UserId, aggregate.StoreId);

        return Map(aggregate);
    }

    internal static bool CanDecide(IUserContext user)
    {
        if (user.IsDrsStaff)
        {
            return true;
        }

        return user.Role is Domain.VoresPantRole.Kobmand
                        or Domain.VoresPantRole.Distriktchef
                        or Domain.VoresPantRole.Hovedkontor;
    }

    internal static ApprovalDto Map(ApprovalRequest a) => new(
        Id: a.Id,
        StoreId: a.StoreId,
        Subject: a.Subject,
        Reason: a.Reason,
        Detail: a.Detail,
        Status: a.Status.ToString().ToLowerInvariant(),
        RaisedByUserId: a.RaisedByUserId,
        DecidedByUserId: a.DecidedByUserId,
        DecisionNote: a.DecisionNote,
        CreatedUtc: a.CreatedUtc,
        DecidedUtc: a.DecidedUtc);
}

/// <summary>Handles <see cref="WithdrawApprovalCommand"/>.</summary>
public sealed class WithdrawApprovalCommandHandler : IRequestHandler<WithdrawApprovalCommand, ApprovalDto>
{
    private readonly IApprovalRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<WithdrawApprovalCommandHandler> _log;

    public WithdrawApprovalCommandHandler(
        IApprovalRepository repo,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        ILogger<WithdrawApprovalCommandHandler> log)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ApprovalDto> Handle(WithdrawApprovalCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var aggregate = await _repo.GetAsync(request.ApprovalId, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Approval {request.ApprovalId} not found.");

        // Only the raiser may withdraw their own request.
        if (!string.Equals(aggregate.RaisedByUserId, _user.UserId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Only the raiser may withdraw an approval request.");
        }

        aggregate.Withdraw(_user.UserId, request.Note, _clock);

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        await _repo.UpdateDecisionAsync(aggregate, scope.Connection, scope.Transaction, ct).ConfigureAwait(false);

        foreach (var evt in aggregate.DrainEvents())
        {
            await _publisher.EnqueueAsync(
                DecideApprovalCommandHandler.ApprovalEventsTopic, evt,
                scope.Connection, scope.Transaction, ct).ConfigureAwait(false);
        }

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Approval {ApprovalId} withdrawn by raiser {UserId}",
            aggregate.Id, _user.UserId);

        return DecideApprovalCommandHandler.Map(aggregate);
    }
}
