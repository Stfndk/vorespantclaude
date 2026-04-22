using FluentAssertions;
using Vorespant.Notifications.Worker.Events;
using Vorespant.Notifications.Worker.FanOut;
using Vorespant.Notifications.Worker.Inbox;
using Xunit;

namespace Vorespant.Notifications.UnitTests.FanOut;

/// <summary>
/// Unit tests for <see cref="NotificationCategoryMap"/>. The map is a pure function with no I/O,
/// so the suite is exhaustive: every event type × every relevant branch of severity, title choice,
/// and DRS-staff opt-in.
/// </summary>
public sealed class NotificationCategoryMapTests
{
    // -------------------------------------------------------------------------
    // ApprovalDecided
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("approved",  "Godkendelse bekræftet",         (int)NotificationSeverity.Info)]
    [InlineData("rejected",  "Godkendelse afvist",            (int)NotificationSeverity.Warning)]
    [InlineData("withdrawn", "Godkendelse trukket tilbage",   (int)NotificationSeverity.Info)]
    [InlineData("other",     "Godkendelse opdateret",         (int)NotificationSeverity.Info)]
    public void Approval_decided_maps_title_and_severity_per_decision(
        string decision, string expectedTitle, int expectedSeverityInt)
    {
        var approvalId = Guid.NewGuid();
        var evt = new DomainEvents.ApprovalDecided(
            ApprovalId: approvalId,
            Subject: "visit",
            SubjectId: Guid.NewGuid(),
            StoreId: "S-100",
            RaisedByUserId: "U-1",
            DecidedByUserId: "U-2",
            Decision: decision,
            DecisionNote: null,
            DecidedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Category.Should().Be(NotificationCategory.ApprovalDecision);
        result.Severity.Should().Be((NotificationSeverity)expectedSeverityInt);
        result.Title.Should().Be(expectedTitle);
        result.StoreId.Should().Be("S-100");
        result.ActionUrl.Should().Be($"/approvals/{approvalId:D}");
        result.IncludeDrsStaff.Should().BeFalse();
    }

    [Fact]
    public void Approval_decided_includes_decision_note_in_body_when_present()
    {
        var evt = new DomainEvents.ApprovalDecided(
            ApprovalId: Guid.NewGuid(),
            Subject: "visit",
            SubjectId: Guid.NewGuid(),
            StoreId: "S-100",
            RaisedByUserId: "U-1",
            DecidedByUserId: "U-2",
            Decision: "approved",
            DecisionNote: "Ser fint ud",
            DecidedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Body.Should().Contain("Ser fint ud");
        result.Body.Should().Contain("godkendt");
    }

    // -------------------------------------------------------------------------
    // VisitStateChanged
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("AutoApproved",    "Afhentning godkendt automatisk", (int)NotificationSeverity.Info)]
    [InlineData("PendingApproval", "Afhentning afventer godkendelse", (int)NotificationSeverity.Info)]
    [InlineData("Scheduled",       "Afhentning planlagt",             (int)NotificationSeverity.Info)]
    [InlineData("Cancelled",       "Afhentning aflyst",               (int)NotificationSeverity.Warning)]
    [InlineData("Completed",       "Afhentning gennemført",           (int)NotificationSeverity.Info)]
    [InlineData("SomethingElse",   "Afhentning opdateret",            (int)NotificationSeverity.Info)]
    public void Visit_state_changed_maps_title_and_severity_per_status(
        string newStatus, string expectedTitle, int expectedSeverityInt)
    {
        var visitId = Guid.NewGuid();
        var evt = new DomainEvents.VisitStateChanged(
            VisitId: visitId,
            StoreId: "S-100",
            RequestedByUserId: "U-1",
            PreviousStatus: "Pending",
            NewStatus: newStatus,
            ScheduledForUtc: new DateTimeOffset(2026, 5, 1, 9, 0, 0, TimeSpan.Zero),
            StaffNote: null,
            ChangedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Category.Should().Be(NotificationCategory.VisitUpdate);
        result.Severity.Should().Be((NotificationSeverity)expectedSeverityInt);
        result.Title.Should().Be(expectedTitle);
        result.ActionUrl.Should().Be($"/visits/{visitId:D}");
        result.IncludeDrsStaff.Should().BeFalse();
    }

    // -------------------------------------------------------------------------
    // ServiceCaseStateChanged
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("p1", (int)NotificationSeverity.Critical, true)]
    [InlineData("p2", (int)NotificationSeverity.Warning,  false)]
    [InlineData("p3", (int)NotificationSeverity.Info,     false)]
    public void ServiceCase_severity_maps_to_taxonomy_and_p1_opts_in_drs_staff(
        string severity, int expectedSeverityInt, bool expectedIncludeDrsStaff)
    {
        var caseId = Guid.NewGuid();
        var evt = new DomainEvents.ServiceCaseStateChanged(
            ServiceCaseId: caseId,
            StoreId: "S-100",
            RvmSerial: "RVM-42",
            RaisedByUserId: "U-1",
            AssignedToUserId: "U-3",
            PreviousStatus: "Open",
            NewStatus: "Escalated",
            Severity: severity,
            Summary: "Can't restart",
            ChangedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Category.Should().Be(NotificationCategory.ServiceCase);
        result.Severity.Should().Be((NotificationSeverity)expectedSeverityInt);
        result.IncludeDrsStaff.Should().Be(expectedIncludeDrsStaff);
        result.Title.Should().Be("Servicesag eskaleret");
        result.Body.Should().Be("RVM-42: Can't restart");
        result.ActionUrl.Should().Be($"/cases/{caseId:D}");
    }

    // -------------------------------------------------------------------------
    // RvmResetCompleted
    // -------------------------------------------------------------------------

    [Fact]
    public void RvmReset_successful_is_info_and_does_not_page_drs()
    {
        var evt = new DomainEvents.RvmResetCompleted(
            ResetId: Guid.NewGuid(),
            RvmSerial: "RVM-1",
            StoreId: "S-100",
            PerformedByUserId: "U-1",
            Success: true,
            FailureReason: null,
            CompletedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Category.Should().Be(NotificationCategory.RvmAlert);
        result.Severity.Should().Be(NotificationSeverity.Info);
        result.Title.Should().Be("RVM nulstillet");
        result.IncludeDrsStaff.Should().BeFalse();
        result.ActionUrl.Should().Be("/rvm/RVM-1");
    }

    [Fact]
    public void RvmReset_failure_is_warning_and_pages_drs_with_reason()
    {
        var evt = new DomainEvents.RvmResetCompleted(
            ResetId: Guid.NewGuid(),
            RvmSerial: "RVM-1",
            StoreId: "S-100",
            PerformedByUserId: "U-1",
            Success: false,
            FailureReason: "Sensor offline",
            CompletedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Severity.Should().Be(NotificationSeverity.Warning);
        result.Title.Should().Be("RVM-nulstilling fejlede");
        result.Body.Should().Contain("Sensor offline");
        result.IncludeDrsStaff.Should().BeTrue();
    }

    // -------------------------------------------------------------------------
    // AnnouncementPublished
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("info",     (int)NotificationSeverity.Info)]
    [InlineData("warning",  (int)NotificationSeverity.Warning)]
    [InlineData("critical", (int)NotificationSeverity.Critical)]
    [InlineData("unknown",  (int)NotificationSeverity.Info)]
    public void Announcement_maps_severity_and_always_opts_in_drs_staff(
        string severity, int expectedSeverityInt)
    {
        var announcementId = Guid.NewGuid();
        var evt = new DomainEvents.AnnouncementPublished(
            AnnouncementId: announcementId,
            Title: "Planlagt vedligehold",
            Body: "Systemet er utilgængeligt i aften.",
            Audience: "all",
            StoreFilter: null,
            Severity: severity,
            PublishedAtUtc: DateTimeOffset.UtcNow);

        var result = NotificationCategoryMap.Categorise(evt);

        result.Category.Should().Be(NotificationCategory.Announcement);
        result.Severity.Should().Be((NotificationSeverity)expectedSeverityInt);
        result.Title.Should().Be("Planlagt vedligehold");
        result.Body.Should().Be("Systemet er utilgængeligt i aften.");
        result.ActionUrl.Should().Be($"/announcements/{announcementId:D}");
        result.IncludeDrsStaff.Should().BeTrue();
    }

    // -------------------------------------------------------------------------
    // Unsupported event
    // -------------------------------------------------------------------------

    [Fact]
    public void Unsupported_event_type_throws_ArgumentException()
    {
        var act = () => NotificationCategoryMap.Categorise(new { Unknown = true });

        act.Should().Throw<ArgumentException>();
    }
}
