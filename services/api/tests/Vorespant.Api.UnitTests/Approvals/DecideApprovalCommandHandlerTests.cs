using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Approvals.Commands;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Application.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Approvals;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.UnitTests.Approvals;

/// <summary>
/// Verifies the authZ and outbox wiring on the decide/withdraw command path.
/// Uses real <see cref="ApprovalRequest"/> aggregates (rather than mocks) so
/// we cover the repo → aggregate → outbox pipeline end-to-end in the handler.
/// </summary>
public class DecideApprovalCommandHandlerTests
{
    private const string StoreId = "1001";
    private const string DeciderId = "user-decider";
    private const string RaiserId = "user-raiser";
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    // ---------- Decide (approve / reject) --------------------------------

    [Fact]
    public async Task Unauthenticated_caller_is_rejected()
    {
        var (handler, _, _, _, user, _) = BuildDecide();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Approve, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Theory]
    [InlineData(VoresPantRole.Flaskedreng)]
    [InlineData(VoresPantRole.Souschef)]
    public async Task Store_users_below_kobmand_cannot_decide(VoresPantRole role)
    {
        var (handler, _, _, _, user, _) = BuildDecide();
        user.Role.Returns(role);
        user.IsDrsStaff.Returns(false);

        var act = () => handler.Handle(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Approve, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Missing_aggregate_surfaces_as_KeyNotFound()
    {
        var (handler, repo, _, _, user, _) = BuildDecide();
        user.Role.Returns(VoresPantRole.Kobmand);
        repo.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(null));

        var act = () => handler.Handle(
            new DecideApprovalCommand(Guid.NewGuid(), ApprovalDecisionKind.Approve, null), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Caller_outside_store_scope_is_rejected()
    {
        var (handler, repo, _, _, user, clock) = BuildDecide();
        user.Role.Returns(VoresPantRole.Kobmand);
        user.CanAccessStore(StoreId).Returns(false);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, RaiserId, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var act = () => handler.Handle(
            new DecideApprovalCommand(aggregate.Id, ApprovalDecisionKind.Approve, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Approve_commits_and_fans_decision_event_to_outbox()
    {
        var (handler, repo, uow, publisher, user, clock) = BuildDecide();
        user.Role.Returns(VoresPantRole.Kobmand);
        user.CanAccessStore(StoreId).Returns(true);
        user.UserId.Returns(DeciderId);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, RaiserId, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var dto = await handler.Handle(
            new DecideApprovalCommand(aggregate.Id, ApprovalDecisionKind.Approve, "ok"), CancellationToken.None);

        dto.Status.Should().Be("approved");
        dto.DecidedByUserId.Should().Be(DeciderId);
        dto.DecisionNote.Should().Be("ok");

        await uow.Received(1).BeginAsync(Arg.Any<CancellationToken>());
        await repo.Received(1).UpdateDecisionAsync(
            aggregate, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await publisher.Received(1).EnqueueAsync(
            DecideApprovalCommandHandler.ApprovalEventsTopic,
            Arg.Is<ApprovalDecidedEvent>(e => e.Decision == ApprovalStatus.Approved && e.DecidedByUserId == DeciderId),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reject_emits_Rejected_event_on_outbox()
    {
        var (handler, repo, _, publisher, user, clock) = BuildDecide();
        user.Role.Returns(VoresPantRole.Kobmand);
        user.CanAccessStore(StoreId).Returns(true);
        user.UserId.Returns(DeciderId);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, RaiserId, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var dto = await handler.Handle(
            new DecideApprovalCommand(aggregate.Id, ApprovalDecisionKind.Reject, "miscount"), CancellationToken.None);

        dto.Status.Should().Be("rejected");
        await publisher.Received(1).EnqueueAsync(
            DecideApprovalCommandHandler.ApprovalEventsTopic,
            Arg.Is<ApprovalDecidedEvent>(e => e.Decision == ApprovalStatus.Rejected),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deciding_an_already_decided_aggregate_bubbles_state_exception()
    {
        var (handler, repo, _, _, user, clock) = BuildDecide();
        user.Role.Returns(VoresPantRole.Kobmand);
        user.CanAccessStore(StoreId).Returns(true);
        user.UserId.Returns(DeciderId);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, RaiserId, clock);
        aggregate.Approve(DeciderId, null, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var act = () => handler.Handle(
            new DecideApprovalCommand(aggregate.Id, ApprovalDecisionKind.Approve, null), CancellationToken.None);

        // The global middleware maps this to 409 Conflict — the handler must not swallow it.
        await act.Should().ThrowAsync<ApprovalStateException>();
    }

    [Fact]
    public async Task DRS_staff_can_decide_any_store()
    {
        var (handler, repo, _, _, user, clock) = BuildDecide();
        user.IsDrsStaff.Returns(true);
        user.Role.Returns(VoresPantRole.DrsKs);
        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        user.UserId.Returns(DeciderId);

        var aggregate = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, RaiserId, clock);
        repo.GetAsync(aggregate.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ApprovalRequest?>(aggregate));

        var dto = await handler.Handle(
            new DecideApprovalCommand(aggregate.Id, ApprovalDecisionKind.Approve, null), CancellationToken.None);

        dto.Status.Should().Be("approved");
    }

    // ---------- Helpers -----------------------------------------------------

    private static (DecideApprovalCommandHandler handler,
                    IApprovalRepository repo,
                    IUnitOfWork uow,
                    IMessagePublisher publisher,
                    IUserContext user,
                    IClock clock) BuildDecide()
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

        var handler = new DecideApprovalCommandHandler(
            repo, uow, publisher, user, clockSub, NullLogger<DecideApprovalCommandHandler>.Instance);
        return (handler, repo, uow, publisher, user, clockSub);
    }
}
