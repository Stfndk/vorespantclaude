using FluentAssertions;
using Vorespant.Domain.Visits;
using Xunit;

namespace Vorespant.Api.UnitTests.Visits;

/// <summary>
/// Pure-domain tests for the <see cref="Visit"/> aggregate. No MediatR, no DB —
/// the aggregate should be fully exercisable in isolation.
/// </summary>
public class VisitAggregateTests
{
    private static readonly Guid StoreId = Guid.Parse("0195c9a2-1111-7000-8000-000000000001");
    private static readonly Guid RequesterId = Guid.Parse("0195c9a2-2222-7000-8000-000000000002");
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);
    private static readonly DateTimeOffset FarFuture = Now.AddDays(7);

    [Fact]
    public void RequestNew_creates_visit_in_Requested_state_and_raises_initial_event()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);

        visit.Status.Should().Be(VisitDomainStatus.Requested);
        visit.StoreId.Should().Be(StoreId);
        visit.ScheduledFor.Should().Be(FarFuture);
        visit.RequestedByUserId.Should().Be(RequesterId);
        visit.DomainEvents.Should().HaveCount(1);
        visit.DomainEvents[0].NewStatus.Should().Be(VisitDomainStatus.Requested);
        visit.DomainEvents[0].PreviousStatus.Should().Be(VisitDomainStatus.Unknown);
    }

    [Fact]
    public void RequestNew_rejects_non_utc_scheduled_for()
    {
        var localOffset = new DateTimeOffset(2026, 04, 21, 12, 00, 00, TimeSpan.FromHours(2));
        var act = () => Visit.RequestNew(StoreId, localOffset, RequesterId, Now);
        act.Should().Throw<ArgumentException>().WithMessage("*UTC*");
    }

    [Fact]
    public void EvaluateAutoApprove_transitions_to_AutoApproved_when_clears_rule()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.ClearDomainEvents();

        visit.EvaluateAutoApprove(clearsAutoApprove: true, reason: null, occurredAtUtc: Now);

        visit.Status.Should().Be(VisitDomainStatus.AutoApproved);
        visit.AutoApprovedAt.Should().Be(Now);
        visit.DomainEvents.Should().HaveCount(1);
        visit.DomainEvents[0].NewStatus.Should().Be(VisitDomainStatus.AutoApproved);
    }

    [Fact]
    public void EvaluateAutoApprove_transitions_to_PendingApproval_when_blocked()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.ClearDomainEvents();

        visit.EvaluateAutoApprove(clearsAutoApprove: false, reason: "no capacity", occurredAtUtc: Now);

        visit.Status.Should().Be(VisitDomainStatus.PendingApproval);
        visit.AutoApprovedAt.Should().BeNull();
        visit.Notes.Should().Be("no capacity");
    }

    [Fact]
    public void ApproveByStaff_flips_PendingApproval_to_AutoApproved()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(false, "no capacity", Now);
        visit.ClearDomainEvents();

        visit.ApproveByStaff(Guid.NewGuid(), "drs-ks", "manual clearance", Now);

        visit.Status.Should().Be(VisitDomainStatus.AutoApproved);
        visit.DomainEvents.Should().HaveCount(1);
    }

    [Fact]
    public void ApproveByStaff_on_AutoApproved_throws_invalid_transition()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(true, null, Now);

        var act = () => visit.ApproveByStaff(Guid.NewGuid(), "drs-ks", null, Now);

        act.Should().Throw<VisitStateException>()
           .Where(e => e.Code == "visit_invalid_transition_staff-approve");
    }

    [Fact]
    public void Reschedule_returns_to_Requested_and_clears_AutoApprovedAt()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(true, null, Now);

        var newDate = FarFuture.AddDays(1);
        visit.Reschedule(newDate, RequesterId, "store", "changed mind", Now);

        visit.Status.Should().Be(VisitDomainStatus.Requested);
        visit.ScheduledFor.Should().Be(newDate);
        visit.AutoApprovedAt.Should().BeNull();
    }

    [Fact]
    public void Reschedule_on_Completed_throws_invalid_transition()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(true, null, Now);
        visit.MarkScheduled(Guid.NewGuid(), "driver", Now);
        visit.Complete(Guid.NewGuid(), "driver", Now);

        var act = () => visit.Reschedule(FarFuture.AddDays(2), RequesterId, "store", null, Now);

        act.Should().Throw<VisitStateException>()
           .Where(e => e.Code == "visit_invalid_transition_reschedule");
    }

    [Fact]
    public void Cancel_is_allowed_from_any_pre_terminal_state_and_records_reason()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(true, null, Now);

        visit.Cancel(RequesterId, "store", "store closed", Now);

        visit.Status.Should().Be(VisitDomainStatus.Cancelled);
        visit.Notes.Should().Be("store closed");
    }

    [Fact]
    public void Cancel_on_already_cancelled_throws_invalid_transition()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.Cancel(RequesterId, "store", "done", Now);

        var act = () => visit.Cancel(RequesterId, "store", "again", Now);

        act.Should().Throw<VisitStateException>()
           .Where(e => e.Code == "visit_invalid_transition_cancel");
    }

    [Fact]
    public void Complete_on_Scheduled_transitions_to_Completed()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(true, null, Now);
        visit.MarkScheduled(Guid.NewGuid(), "driver", Now);

        visit.Complete(Guid.NewGuid(), "driver", Now);

        visit.Status.Should().Be(VisitDomainStatus.Completed);
    }

    [Fact]
    public void Complete_on_PendingApproval_throws_invalid_transition()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.EvaluateAutoApprove(false, "no capacity", Now);

        var act = () => visit.Complete(Guid.NewGuid(), "driver", Now);

        act.Should().Throw<VisitStateException>()
           .Where(e => e.Code == "visit_invalid_transition_complete");
    }

    [Fact]
    public void AssignId_rejects_double_assignment()
    {
        var visit = Visit.RequestNew(StoreId, FarFuture, RequesterId, Now);
        visit.AssignId(Guid.NewGuid());

        var act = () => visit.AssignId(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>().WithMessage("*already assigned*");
    }
}
