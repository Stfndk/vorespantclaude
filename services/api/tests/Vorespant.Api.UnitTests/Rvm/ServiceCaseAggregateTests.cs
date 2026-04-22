using FluentAssertions;
using Vorespant.Domain.Rvm;
using Xunit;

namespace Vorespant.Api.UnitTests.Rvm;

/// <summary>
/// Pure-domain tests for the <see cref="ServiceCase"/> aggregate. No MediatR,
/// no DB — mirrors the approach used for <c>VisitAggregateTests</c>.
/// </summary>
public class ServiceCaseAggregateTests
{
    private static readonly Guid StoreId = Guid.Parse("0195c9a2-1111-7000-8000-000000000001");
    private static readonly Guid OpenerId = Guid.Parse("0195c9a2-2222-7000-8000-000000000002");
    private static readonly Guid TechId = Guid.Parse("0195c9a2-3333-7000-8000-000000000003");
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    private const string Serial = "VP-1234";
    private const string Description = "RVM stuck on reboot loop, alarm A005";

    [Fact]
    public void OpenNew_creates_case_in_Open_state_and_raises_initial_event()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);

        @case.Status.Should().Be(ServiceCaseStatus.Open);
        @case.StoreId.Should().Be(StoreId);
        @case.RvmSerial.Should().Be(Serial);
        @case.Description.Should().Be(Description);
        @case.OpenedByUserId.Should().Be(OpenerId);
        @case.OpenedAt.Should().Be(Now);
        @case.ClosedAt.Should().BeNull();
        @case.TomraTicketId.Should().BeNull();
        @case.DomainEvents.Should().HaveCount(1);
        @case.DomainEvents[0].PreviousStatus.Should().Be(ServiceCaseStatus.Unknown);
        @case.DomainEvents[0].NewStatus.Should().Be(ServiceCaseStatus.Open);
    }

    [Fact]
    public void OpenNew_rejects_non_utc_occurred_at()
    {
        var localOffset = new DateTimeOffset(2026, 04, 21, 14, 00, 00, TimeSpan.FromHours(2));
        var act = () => ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", localOffset);
        act.Should().Throw<ArgumentException>().WithMessage("*UTC*");
    }

    [Fact]
    public void OpenNew_rejects_empty_rvm_serial()
    {
        var act = () => ServiceCase.OpenNew(StoreId, "   ", Description, OpenerId, "kobmand", Now);
        act.Should().Throw<ArgumentException>().WithMessage("*serial*");
    }

    [Fact]
    public void OpenNew_rejects_empty_description()
    {
        var act = () => ServiceCase.OpenNew(StoreId, Serial, "   ", OpenerId, "kobmand", Now);
        act.Should().Throw<ArgumentException>().WithMessage("*escription*");
    }

    [Fact]
    public void AttachTomraTicket_stamps_ticket_once()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);

        @case.AttachTomraTicket("TOMRA-42");

        @case.TomraTicketId.Should().Be("TOMRA-42");
    }

    [Fact]
    public void AttachTomraTicket_rejects_double_attach()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.AttachTomraTicket("TOMRA-42");

        var act = () => @case.AttachTomraTicket("TOMRA-43");

        act.Should().Throw<InvalidOperationException>().WithMessage("*already*");
    }

    [Fact]
    public void MarkInProgress_transitions_Open_to_InProgress_and_assigns_user()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.ClearDomainEvents();

        @case.MarkInProgress(TechId, "drs-tech", "picked up", Now.AddMinutes(5));

        @case.Status.Should().Be(ServiceCaseStatus.InProgress);
        @case.AssignedToUserId.Should().Be(TechId);
        @case.Reason.Should().Be("picked up");
        @case.DomainEvents.Should().HaveCount(1);
        @case.DomainEvents[0].NewStatus.Should().Be(ServiceCaseStatus.InProgress);
    }

    [Fact]
    public void MarkInProgress_from_non_Open_throws_invalid_transition()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));

        var act = () => @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(10));

        act.Should().Throw<ServiceCaseStateException>()
           .Where(e => e.Code == "servicecase_invalid_transition_mark-in-progress");
    }

    [Fact]
    public void Escalate_is_allowed_from_Open()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.ClearDomainEvents();

        @case.Escalate(OpenerId, "kobmand", "ignored overnight", Now.AddHours(12));

        @case.Status.Should().Be(ServiceCaseStatus.Escalated);
        @case.Reason.Should().Be("ignored overnight");
        @case.DomainEvents.Should().ContainSingle()
             .Which.NewStatus.Should().Be(ServiceCaseStatus.Escalated);
    }

    [Fact]
    public void Escalate_is_allowed_from_InProgress()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.ClearDomainEvents();

        @case.Escalate(TechId, "drs-tech", "repeat fault", Now.AddHours(1));

        @case.Status.Should().Be(ServiceCaseStatus.Escalated);
    }

    [Fact]
    public void Escalate_from_Resolved_throws_invalid_transition()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.Resolve(TechId, "drs-tech", "fixed", Now.AddHours(1));

        var act = () => @case.Escalate(TechId, "drs-tech", "no", Now.AddHours(2));

        act.Should().Throw<ServiceCaseStateException>()
           .Where(e => e.Code == "servicecase_invalid_transition_escalate");
    }

    [Fact]
    public void Resolve_is_allowed_from_InProgress_and_Escalated()
    {
        var fromInProgress = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        fromInProgress.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        fromInProgress.Resolve(TechId, "drs-tech", "replaced belt", Now.AddHours(1));
        fromInProgress.Status.Should().Be(ServiceCaseStatus.Resolved);

        var fromEscalated = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        fromEscalated.Escalate(OpenerId, "kobmand", null, Now.AddMinutes(10));
        fromEscalated.Resolve(TechId, "drs-tsg", "full rebuild", Now.AddHours(4));
        fromEscalated.Status.Should().Be(ServiceCaseStatus.Resolved);
    }

    [Fact]
    public void CloseByCustomer_stamps_ClosedAt_and_reaches_Closed_terminal()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.Resolve(TechId, "drs-tech", "fixed", Now.AddHours(1));

        @case.CloseByCustomer(OpenerId, "kobmand", "confirmed", Now.AddHours(2));

        @case.Status.Should().Be(ServiceCaseStatus.Closed);
        @case.ClosedAt.Should().Be(Now.AddHours(2));
    }

    [Fact]
    public void CloseByCustomer_from_Open_throws_invalid_transition()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);

        var act = () => @case.CloseByCustomer(OpenerId, "kobmand", null, Now.AddHours(1));

        act.Should().Throw<ServiceCaseStateException>()
           .Where(e => e.Code == "servicecase_invalid_transition_close-by-customer");
    }

    [Fact]
    public void AutoClose_requires_non_empty_reason()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.Resolve(TechId, "drs-tech", "fixed", Now.AddHours(1));

        var act = () => @case.AutoClose("   ", Now.AddDays(3));

        act.Should().Throw<ArgumentException>().WithMessage("*reason*");
    }

    [Fact]
    public void AutoClose_from_Resolved_transitions_to_Closed_with_system_actor()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.Resolve(TechId, "drs-tech", "fixed", Now.AddHours(1));
        @case.ClearDomainEvents();

        @case.AutoClose("customer inactive 72h", Now.AddDays(3));

        @case.Status.Should().Be(ServiceCaseStatus.Closed);
        @case.ClosedAt.Should().Be(Now.AddDays(3));
        @case.Reason.Should().Be("customer inactive 72h");
        @case.DomainEvents.Should().ContainSingle()
             .Which.ActorRole.Should().Be("system");
    }

    [Fact]
    public void Cancel_is_allowed_from_any_pre_terminal_state()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);

        @case.Cancel(OpenerId, "kobmand", "duplicate of case 123", Now.AddMinutes(2));

        @case.Status.Should().Be(ServiceCaseStatus.Cancelled);
        @case.ClosedAt.Should().Be(Now.AddMinutes(2));
        @case.Reason.Should().Be("duplicate of case 123");
    }

    [Fact]
    public void Cancel_from_already_Closed_throws_invalid_transition()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.MarkInProgress(TechId, "drs-tech", null, Now.AddMinutes(5));
        @case.Resolve(TechId, "drs-tech", "fixed", Now.AddHours(1));
        @case.CloseByCustomer(OpenerId, "kobmand", "ok", Now.AddHours(2));

        var act = () => @case.Cancel(OpenerId, "kobmand", "too late", Now.AddHours(3));

        act.Should().Throw<ServiceCaseStateException>()
           .Where(e => e.Code == "servicecase_invalid_transition_cancel");
    }

    [Fact]
    public void AssignId_rejects_double_assignment()
    {
        var @case = ServiceCase.OpenNew(StoreId, Serial, Description, OpenerId, "kobmand", Now);
        @case.AssignId(Guid.NewGuid());

        var act = () => @case.AssignId(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>().WithMessage("*already*");
    }

    [Fact]
    public void Hydrate_reconstitutes_aggregate_without_raising_events()
    {
        var id = Guid.NewGuid();
        var @case = ServiceCase.Hydrate(
            id: id,
            storeId: StoreId,
            rvmSerial: Serial,
            status: ServiceCaseStatus.InProgress,
            description: Description,
            openedByUserId: OpenerId,
            assignedToUserId: TechId,
            tomraTicketId: "TOMRA-42",
            reason: "fixed",
            openedAt: Now,
            closedAt: null,
            rowVersion: new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 });

        @case.Id.Should().Be(id);
        @case.Status.Should().Be(ServiceCaseStatus.InProgress);
        @case.TomraTicketId.Should().Be("TOMRA-42");
        @case.DomainEvents.Should().BeEmpty();
    }
}
