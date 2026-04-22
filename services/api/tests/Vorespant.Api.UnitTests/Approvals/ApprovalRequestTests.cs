using FluentAssertions;
using NSubstitute;
using Vorespant.Common;
using Vorespant.Domain.Approvals;
using Xunit;

namespace Vorespant.Api.UnitTests.Approvals;

/// <summary>
/// Pure-domain tests for <see cref="ApprovalRequest"/>. Exercises the state
/// machine and event-raising contract without touching MediatR, Dapper, or DI.
/// </summary>
public class ApprovalRequestTests
{
    private const string StoreId = "1001";
    private const string Raiser = "user-raiser";
    private const string Decider = "user-decider";
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 10, 00, 00, TimeSpan.Zero);

    private static IClock ClockAt(DateTimeOffset t)
    {
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(t);
        return clock;
    }

    [Fact]
    public void Raise_produces_pending_aggregate_with_expected_scalars()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", "observed=+14%", Raiser, ClockAt(Now));

        r.Id.Should().NotBeEmpty();
        r.StoreId.Should().Be(StoreId);
        r.Subject.Should().Be("deposit-deviation");
        r.Reason.Should().Be("over_ten_percent");
        r.Detail.Should().Be("observed=+14%");
        r.Status.Should().Be(ApprovalStatus.Pending);
        r.RaisedByUserId.Should().Be(Raiser);
        r.CreatedUtc.Should().Be(Now);
        r.DecidedByUserId.Should().BeNull();
        r.DecidedUtc.Should().BeNull();
        r.DecisionNote.Should().BeNull();

        // Events are drained only on transitions, not on raise — the INSERT row
        // itself is the signal that a new pending approval exists.
        r.DrainEvents().Should().BeEmpty();
    }

    [Theory]
    [InlineData("", "subject", "reason")]
    [InlineData("store", "", "reason")]
    [InlineData("store", "subject", "")]
    public void Raise_rejects_blank_required_arguments(string storeId, string subject, string reason)
    {
        var act = () => ApprovalRequest.Raise(storeId, subject, reason, null, Raiser, ClockAt(Now));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Approve_moves_to_Approved_and_raises_event_with_decider_stamp()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));
        var decidedAt = Now.AddMinutes(5);

        r.Approve(Decider, "looks correct", ClockAt(decidedAt));

        r.Status.Should().Be(ApprovalStatus.Approved);
        r.DecidedByUserId.Should().Be(Decider);
        r.DecidedUtc.Should().Be(decidedAt);
        r.DecisionNote.Should().Be("looks correct");

        var events = r.DrainEvents();
        events.Should().HaveCount(1);
        events[0].ApprovalId.Should().Be(r.Id);
        events[0].Decision.Should().Be(ApprovalStatus.Approved);
        events[0].DecidedByUserId.Should().Be(Decider);
        events[0].DecidedUtc.Should().Be(decidedAt);
        events[0].Subject.Should().Be("deposit-deviation");
        events[0].StoreId.Should().Be(StoreId);

        // Draining empties the buffer.
        r.DrainEvents().Should().BeEmpty();
    }

    [Fact]
    public void Reject_moves_to_Rejected_and_raises_event()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));

        r.Reject(Decider, "miscount suspected", ClockAt(Now));

        r.Status.Should().Be(ApprovalStatus.Rejected);
        r.DecisionNote.Should().Be("miscount suspected");
        r.DrainEvents().Should().ContainSingle(e => e.Decision == ApprovalStatus.Rejected);
    }

    [Fact]
    public void Withdraw_moves_to_Withdrawn_and_raises_event()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));

        r.Withdraw(Raiser, "changed my mind", ClockAt(Now));

        r.Status.Should().Be(ApprovalStatus.Withdrawn);
        r.DecisionNote.Should().Be("changed my mind");
        r.DrainEvents().Should().ContainSingle(e => e.Decision == ApprovalStatus.Withdrawn);
    }

    [Fact]
    public void Approving_an_already_decided_request_throws_state_exception()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));
        r.Approve(Decider, null, ClockAt(Now));

        var act = () => r.Approve(Decider, null, ClockAt(Now));

        act.Should().Throw<ApprovalStateException>()
           .Which.Code.Should().Be("approval_invalid_transition_approved");
    }

    [Fact]
    public void Rejecting_a_withdrawn_request_throws_state_exception()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));
        r.Withdraw(Raiser, null, ClockAt(Now));

        var act = () => r.Reject(Decider, null, ClockAt(Now));

        act.Should().Throw<ApprovalStateException>()
           .Which.Code.Should().Be("approval_invalid_transition_rejected");
    }

    [Fact]
    public void Transition_rejects_blank_decider_id()
    {
        var r = ApprovalRequest.Raise(StoreId, "deposit-deviation", "over_ten_percent", null, Raiser, ClockAt(Now));
        var act = () => r.Approve("", null, ClockAt(Now));
        act.Should().Throw<ArgumentException>();
    }
}
