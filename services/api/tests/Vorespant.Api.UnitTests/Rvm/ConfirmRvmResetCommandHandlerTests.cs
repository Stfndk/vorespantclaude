using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Rvm;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.UnitTests.Rvm;

/// <summary>
/// Unit tests for <see cref="ConfirmRvmResetCommandHandler"/> — proves the
/// GAP-003 quota branching, DIS round-trip, outbox wiring, and that a failed
/// DIS call rolls back the quota reserve (i.e. we do NOT call CommitAsync).
/// </summary>
public class ConfirmRvmResetCommandHandlerTests
{
    private const string Serial = "VP-1234";
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Handle_successful_reset_commits_and_enqueues_event()
    {
        var (handler, resets, dis, scope, publisher, _) = Build();

        resets.TryReserveQuotaAsync(Serial, Arg.Any<DateOnly>(), 3, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult<int?>(1));
        resets.InsertAsync(Arg.Any<RvmReset>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult(Guid.NewGuid()));
        dis.SendRvmResetAsync(Serial, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
           .Returns(Task.FromResult(new DisResetResponse(Accepted: true, FailureReason: null)));

        var dto = await handler.Handle(
            new ConfirmRvmResetCommand(StoreId, Serial, null, ActorId, "kobmand"),
            CancellationToken.None);

        dto.Outcome.Should().Be("success");
        dto.UsedResetsToday.Should().Be(1);
        dto.DailyCap.Should().Be(3);

        await resets.Received(1).StampOutcomeAsync(
            Arg.Any<Guid>(), RvmResetOutcome.Success, Arg.Any<DateTimeOffset>(),
            Arg.Any<string?>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await publisher.Received(1).EnqueueAsync(
            ConfirmRvmResetCommandHandler.RvmEventsTopic,
            Arg.Any<RvmResetCompletedEvent>(),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_when_quota_exceeded_throws_and_does_not_commit()
    {
        var (handler, resets, _, scope, publisher, _) = Build();

        resets.TryReserveQuotaAsync(Serial, Arg.Any<DateOnly>(), 3, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult<int?>(null));   // cap already reached

        var act = () => handler.Handle(
            new ConfirmRvmResetCommand(StoreId, Serial, null, ActorId, "kobmand"),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<RvmQuotaExceededException>();
        ex.Which.RvmSerial.Should().Be(Serial);
        ex.Which.DailyCap.Should().Be(3);

        await resets.DidNotReceive().InsertAsync(Arg.Any<RvmReset>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await publisher.DidNotReceiveWithAnyArgs().EnqueueAsync<object>(default!, default!, default!, default!, default);
        await scope.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_rejects_store_outside_caller_access()
    {
        var (handler, _, _, _, _, user) = Build();
        user.CanAccessStore(StoreId.ToString()).Returns(false);

        var act = () => handler.Handle(
            new ConfirmRvmResetCommand(StoreId, Serial, null, ActorId, "kobmand"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_when_DIS_throws_does_not_commit_and_propagates()
    {
        var (handler, resets, dis, scope, _, _) = Build();

        resets.TryReserveQuotaAsync(Serial, Arg.Any<DateOnly>(), 3, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult<int?>(1));
        resets.InsertAsync(Arg.Any<RvmReset>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult(Guid.NewGuid()));
        dis.SendRvmResetAsync(Serial, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
           .Returns<Task<DisResetResponse>>(_ => throw new HttpRequestException("dis offline"));

        var act = () => handler.Handle(
            new ConfirmRvmResetCommand(StoreId, Serial, null, ActorId, "kobmand"),
            CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>();
        await scope.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_when_DIS_returns_soft_rejection_stamps_Failed_and_still_commits()
    {
        var (handler, resets, dis, scope, _, _) = Build();

        resets.TryReserveQuotaAsync(Serial, Arg.Any<DateOnly>(), 3, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult<int?>(2));
        resets.InsertAsync(Arg.Any<RvmReset>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult(Guid.NewGuid()));
        dis.SendRvmResetAsync(Serial, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
           .Returns(Task.FromResult(new DisResetResponse(Accepted: false, FailureReason: "rvm offline")));

        var dto = await handler.Handle(
            new ConfirmRvmResetCommand(StoreId, Serial, null, ActorId, "kobmand"),
            CancellationToken.None);

        dto.Outcome.Should().Be("failed");
        dto.FailureReason.Should().Be("rvm offline");
        dto.UsedResetsToday.Should().Be(2);
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------------

    private static (ConfirmRvmResetCommandHandler handler,
                    IRvmResetRepository resets,
                    IDisAdapter dis,
                    IUnitOfWorkScope scope,
                    IMessagePublisher publisher,
                    IUserContext user) Build(int dailyCap = 3)
    {
        var resets = Substitute.For<IRvmResetRepository>();
        var alarms = Substitute.For<IRvmAlarmRepository>();
        var dis = Substitute.For<IDisAdapter>();
        var uow = Substitute.For<IUnitOfWork>();
        var publisher = Substitute.For<IMessagePublisher>();
        var user = Substitute.For<IUserContext>();
        var clock = Substitute.For<IClock>();

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        user.UserId.Returns(Guid.NewGuid().ToString());
        user.Role.Returns(VoresPantRole.Kobmand);
        user.Persona.Returns("store");
        clock.UtcNow.Returns(Now);
        clock.CopenhagenNow.Returns(Now.AddHours(2));  // CEST

        var options = Options.Create(new RvmQuotaOptions { DailyResetsPerRvm = dailyCap });

        var handler = new ConfirmRvmResetCommandHandler(
            resets, alarms, dis, uow, publisher, user, clock, options,
            NullLogger<ConfirmRvmResetCommandHandler>.Instance);
        return (handler, resets, dis, scope, publisher, user);
    }
}
