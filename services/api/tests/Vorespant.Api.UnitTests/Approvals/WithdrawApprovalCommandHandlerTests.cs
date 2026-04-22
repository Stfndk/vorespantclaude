using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Approvals.Commands;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Application.Ports;
using Vorespant.Common;
using Vorespant.Domain.Approvals;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.UnitTests.Approvals;

/// <summary>
/// Withdrawals are raiser-only — even DRS staff cannot withdraw on someone
/// else's behalf. They must Reject instead. These tests pin that invariant.
/// </summary>
public class WithdrawApprovalCommandHandlerTests
{
    private const string StoreId = "1001";
    private const string Raiser = "user-raiser";
    private const string Someone = "user-other";
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Unauthenticated_caller_is_rejected()
    {
        var (handler, _, _, _, user, _) = Build();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(
            new WithdrawApprovalCommand(Guid.NewGuid(), null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Non_raiser_cannot_withdraw()
    {
        var (handler, repo, _, _, user, clock) = Build();
        user.UserId.Returns(Someone);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var act = () => handler.Handle(
            new WithdrawApprovalCommand(aggregate.Id, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();

        // Nothing should have been written to the outbox or the DB.
        await repo.DidNotReceiveWithAnyArgs().UpdateDecisionAsync(default!, default!, default!);
    }

    [Fact]
    public async Task Raiser_can_withdraw_and_event_lands_on_outbox()
    {
        var (handler, repo, uow, publisher, user, clock) = Build();
        user.UserId.Returns(Raiser);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var dto = await handler.Handle(
            new WithdrawApprovalCommand(aggregate.Id, "changed mind"), CancellationToken.None);

        dto.Status.Should().Be("withdrawn");
        dto.DecisionNote.Should().Be("changed mind");

        await uow.Received(1).BeginAsync(Arg.Any<CancellationToken>());
        await repo.Received(1).UpdateDecisionAsync(
            aggregate, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await publisher.Received(1).EnqueueAsync(
            DecideApprovalCommandHandler.ApprovalEventsTopic,
            Arg.Is<ApprovalDecidedEvent>(e => e.Decision == ApprovalStatus.Withdrawn),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Missing_aggregate_surfaces_as_KeyNotFound()
    {
        var (handler, repo, _, _, user, _) = Build();
        user.UserId.Returns(Raiser);
        repo.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(null));

        var act = () => handler.Handle(new WithdrawApprovalCommand(Guid.NewGuid(), null), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    private static (WithdrawApprovalCommandHandler handler,
                    IApprovalRepository repo,
                    IUnitOfWork uow,
                    IMessagePublisher publisher,
                    IUserContext user,
                    IClock clock) Build()
    {
        var repo = Substitute.For<IApprovalRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var publisher = Substitute.For<IMessagePublisher>();
        var user = Substitute.For<IUserContext>();
        var clockSub = Substitute.For<IClock>();

        var scope = Substitute.For<IUnitOfWorkScope>();
        scope.Connection.Returns(Substitute.For<IDbConnection>());
        scope.Transaction.Returns(Substitute.For<IDbTransaction>());
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        user.IsAuthenticated.Returns(true);
        clockSub.UtcNow.Returns(Now);

        var handler = new WithdrawApprovalCommandHandler(
            repo, uow, publisher, user, clockSub, NullLogger<WithdrawApprovalCommandHandler>.Instance);
        return (handler, repo, uow, publisher, user, clockSub);
    }
}
