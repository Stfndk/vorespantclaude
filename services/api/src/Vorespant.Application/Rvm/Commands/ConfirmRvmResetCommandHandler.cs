using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports; // IUnitOfWork lives here; reused cross-module
using Vorespant.Common;
using Vorespant.Domain.Rvm;
using Vorespant.Messaging;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Orchestrates the ConfirmRvmReset flow: authorise the store access,
/// atomically reserve the GAP-003 quota slot, send the reset to Tomra DIS,
/// persist the outcome, drain the events to the outbox — all inside one
/// SQL transaction.
/// </summary>
/// <remarks>
/// <para>
/// GAP-003 is enforced by <see cref="IRvmResetRepository.TryReserveQuotaAsync"/>
/// which runs a single statement that atomically increments the daily
/// counter iff it is still below the cap. When the slot is already taken
/// we throw <see cref="RvmQuotaExceededException"/> — the middleware maps
/// it to HTTP 429 with the stable error code <c>rvm_quota_exceeded</c>.
/// </para>
/// <para>
/// The DIS round-trip runs inside the transaction. That is a deliberate
/// choice: if DIS responds synchronously (accepted / rejected) we stamp
/// the outcome on the same row before committing. If DIS errors or times
/// out we roll back the whole thing — including the quota reserve — so a
/// failed reset does NOT count against the store's daily cap.
/// </para>
/// </remarks>
public sealed class ConfirmRvmResetCommandHandler : IRequestHandler<ConfirmRvmResetCommand, RvmResetDto>
{
    /// <summary>Service Bus topic RVM events publish to — matches servicebus.bicep.</summary>
    public const string RvmEventsTopic = "rvm-events";

    private readonly IRvmResetRepository _resets;
    private readonly IRvmAlarmRepository _alarms;
    private readonly IDisAdapter _dis;
    private readonly IUnitOfWork _uow;
    private readonly IMessagePublisher _publisher;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly RvmQuotaOptions _quota;
    private readonly ILogger<ConfirmRvmResetCommandHandler> _log;

    public ConfirmRvmResetCommandHandler(
        IRvmResetRepository resets,
        IRvmAlarmRepository alarms,
        IDisAdapter dis,
        IUnitOfWork uow,
        IMessagePublisher publisher,
        IUserContext user,
        IClock clock,
        IOptions<RvmQuotaOptions> quotaOptions,
        ILogger<ConfirmRvmResetCommandHandler> log)
    {
        _resets = resets ?? throw new ArgumentNullException(nameof(resets));
        _alarms = alarms ?? throw new ArgumentNullException(nameof(alarms));
        _dis = dis ?? throw new ArgumentNullException(nameof(dis));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _quota = (quotaOptions ?? throw new ArgumentNullException(nameof(quotaOptions))).Value;
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<RvmResetDto> Handle(ConfirmRvmResetCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. AuthZ — caller must be tied to the store. Role check happens at the endpoint policy.
        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to reset RVM {Serial} for store {StoreId} they don't belong to",
                _user.UserId, request.RvmSerial, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var nowUtc = _clock.UtcNow;
        var copenhagenNow = _clock.CopenhagenNow;
        var quotaDay = DateOnly.FromDateTime(copenhagenNow.DateTime);
        var rvmSerial = request.RvmSerial.Trim();

        // 2. Open the transactional scope up front so the quota check, DIS call, and
        //    INSERT all live inside one atomic unit.
        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        // 3. GAP-003 atomic quota reserve. Zero rows = cap already reached = 429.
        var usedAfter = await _resets.TryReserveQuotaAsync(
            rvmSerial,
            quotaDay,
            _quota.DailyResetsPerRvm,
            scope.Connection,
            scope.Transaction,
            ct).ConfigureAwait(false);

        if (usedAfter is null)
        {
            _log.LogInformation(
                "RVM {Serial} quota exhausted on {Day} — cap {Cap}",
                rvmSerial, quotaDay, _quota.DailyResetsPerRvm);
            throw new RvmQuotaExceededException(rvmSerial, _quota.DailyResetsPerRvm, _quota.DailyResetsPerRvm);
        }

        // 4. Persist the RvmReset row in Queued outcome — we'll stamp Success/Failed below.
        var reset = new RvmReset(
            Id: Guid.Empty,
            StoreId: request.StoreId,
            RvmSerial: rvmSerial,
            TriggeringAlarmId: request.TriggeringAlarmId,
            ActorUserId: request.ActorUserId,
            ActorRole: request.ActorRole,
            RequestedAt: nowUtc,
            Outcome: RvmResetOutcome.Queued,
            CompletedAt: null,
            FailureReason: null);

        var resetId = await _resets.InsertAsync(reset, scope.Connection, scope.Transaction, ct)
            .ConfigureAwait(false);

        // 5. Fire-and-acknowledge DIS. The adapter throws on inline transport errors (caught below);
        //    returns Accepted=false for soft rejections (auth, offline) which are not roll-back worthy.
        DisResetResponse disResponse;
        try
        {
            disResponse = await _dis.SendRvmResetAsync(rvmSerial, resetId, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogError(ex,
                "DIS adapter threw while resetting RVM {Serial}; rolling back",
                rvmSerial);
            throw;
        }

        var outcome = disResponse.Accepted ? RvmResetOutcome.Success : RvmResetOutcome.Failed;
        var completedAt = _clock.UtcNow;
        await _resets.StampOutcomeAsync(
            resetId,
            outcome,
            completedAt,
            disResponse.FailureReason,
            scope.Connection,
            scope.Transaction,
            ct).ConfigureAwait(false);

        // 6. Enqueue a domain event onto the outbox so downstream subscribers pick it up
        //    (notifications worker → push to store mgmt, KPI aggregator for GAP-003 reporting).
        var evt = new RvmResetCompletedEvent(
            ResetId: resetId,
            StoreId: request.StoreId,
            RvmSerial: rvmSerial,
            TriggeringAlarmId: request.TriggeringAlarmId,
            ActorUserId: request.ActorUserId,
            ActorRole: request.ActorRole,
            Outcome: outcome,
            UsedResetsToday: usedAfter.Value,
            DailyCap: _quota.DailyResetsPerRvm,
            FailureReason: disResponse.FailureReason,
            OccurredAt: completedAt);

        await _publisher.EnqueueAsync(
            RvmEventsTopic,
            evt,
            scope.Connection,
            scope.Transaction,
            ct).ConfigureAwait(false);

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "RVM {Serial} reset {ResetId} outcome {Outcome} — used {Used}/{Cap} on {Day}",
            rvmSerial, resetId, outcome, usedAfter.Value, _quota.DailyResetsPerRvm, quotaDay);

        var stamped = reset with
        {
            Id = resetId,
            Outcome = outcome,
            CompletedAt = completedAt,
            FailureReason = disResponse.FailureReason,
        };

        return RvmResetDto.FromDomain(stamped, usedAfter.Value, _quota.DailyResetsPerRvm);
    }
}
