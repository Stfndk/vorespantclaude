using Vorespant.Notifications.Worker.Events;
using Vorespant.Notifications.Worker.Inbox;

namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// Single place that maps each inbound domain event to its GAP-007 category, severity, and the
/// da-DK title/body the user eventually sees in the inbox. Keeping the mapping pure (no I/O)
/// means it's trivially unit-testable and diff-reviewable by product.
/// </summary>
public static class NotificationCategoryMap
{
    /// <summary>
    /// Translates a strongly-typed domain event into the shape persisted to <c>vp.Notification</c>
    /// and re-published onto the per-channel dispatch queue.
    /// </summary>
    /// <remarks>
    /// Throws <see cref="ArgumentException"/> for unsupported event types — the surrounding
    /// subscriber treats that as a poison message and dead-letters.
    /// </remarks>
    public static CategorisedNotification Categorise(object domainEvent) => domainEvent switch
    {
        DomainEvents.ApprovalDecided e => CategoriseApproval(e),
        DomainEvents.VisitStateChanged e => CategoriseVisit(e),
        DomainEvents.ServiceCaseStateChanged e => CategoriseServiceCase(e),
        DomainEvents.RvmResetCompleted e => CategoriseRvmReset(e),
        DomainEvents.AnnouncementPublished e => CategoriseAnnouncement(e),
        _ => throw new ArgumentException($"Unsupported event type: {domainEvent.GetType().FullName}", nameof(domainEvent)),
    };

    private static CategorisedNotification CategoriseApproval(DomainEvents.ApprovalDecided e)
    {
        var title = e.Decision switch
        {
            "approved" => "Godkendelse bekræftet",
            "rejected" => "Godkendelse afvist",
            "withdrawn" => "Godkendelse trukket tilbage",
            _ => "Godkendelse opdateret",
        };
        var body = string.IsNullOrWhiteSpace(e.DecisionNote)
            ? $"Godkendelse {e.ApprovalId:D} for {e.Subject} er {DanishDecision(e.Decision)}."
            : $"Godkendelse {e.ApprovalId:D} for {e.Subject} er {DanishDecision(e.Decision)}. Note: {e.DecisionNote}";
        return new CategorisedNotification(
            Category: NotificationCategory.ApprovalDecision,
            Severity: e.Decision == "rejected" ? NotificationSeverity.Warning : NotificationSeverity.Info,
            Title: title,
            Body: body,
            StoreId: e.StoreId,
            ActionUrl: $"/approvals/{e.ApprovalId:D}",
            IncludeDrsStaff: false);
    }

    private static CategorisedNotification CategoriseVisit(DomainEvents.VisitStateChanged e)
    {
        var title = e.NewStatus switch
        {
            "AutoApproved" => "Afhentning godkendt automatisk",
            "PendingApproval" => "Afhentning afventer godkendelse",
            "Scheduled" => "Afhentning planlagt",
            "Cancelled" => "Afhentning aflyst",
            "Completed" => "Afhentning gennemført",
            _ => "Afhentning opdateret",
        };
        var severity = e.NewStatus == "Cancelled"
            ? NotificationSeverity.Warning
            : NotificationSeverity.Info;
        var body = $"Afhentning den {e.ScheduledForUtc:yyyy-MM-dd HH:mm} ({e.PreviousStatus} → {e.NewStatus}).";
        return new CategorisedNotification(
            Category: NotificationCategory.VisitUpdate,
            Severity: severity,
            Title: title,
            Body: body,
            StoreId: e.StoreId,
            ActionUrl: $"/visits/{e.VisitId:D}",
            IncludeDrsStaff: false);
    }

    private static CategorisedNotification CategoriseServiceCase(DomainEvents.ServiceCaseStateChanged e)
    {
        var title = e.NewStatus switch
        {
            "Escalated" => "Servicesag eskaleret",
            "Resolved" => "Servicesag løst",
            "Closed" => "Servicesag lukket",
            "Cancelled" => "Servicesag annulleret",
            _ => $"Servicesag {e.NewStatus.ToLowerInvariant()}",
        };
        var severity = e.Severity switch
        {
            "p1" => NotificationSeverity.Critical,
            "p2" => NotificationSeverity.Warning,
            _    => NotificationSeverity.Info,
        };
        return new CategorisedNotification(
            Category: NotificationCategory.ServiceCase,
            Severity: severity,
            Title: title,
            Body: $"{e.RvmSerial}: {e.Summary}",
            StoreId: e.StoreId,
            ActionUrl: $"/cases/{e.ServiceCaseId:D}",
            // P1 incidents fan out to DRS Servicedesk.
            IncludeDrsStaff: e.Severity == "p1");
    }

    private static CategorisedNotification CategoriseRvmReset(DomainEvents.RvmResetCompleted e)
    {
        var title = e.Success ? "RVM nulstillet" : "RVM-nulstilling fejlede";
        var body = e.Success
            ? $"RVM {e.RvmSerial} er nulstillet."
            : $"RVM {e.RvmSerial} kunne ikke nulstilles: {e.FailureReason ?? "ukendt årsag"}.";
        return new CategorisedNotification(
            Category: NotificationCategory.RvmAlert,
            Severity: e.Success ? NotificationSeverity.Info : NotificationSeverity.Warning,
            Title: title,
            Body: body,
            StoreId: e.StoreId,
            ActionUrl: $"/rvm/{e.RvmSerial}",
            IncludeDrsStaff: !e.Success);
    }

    private static CategorisedNotification CategoriseAnnouncement(DomainEvents.AnnouncementPublished e)
    {
        var severity = e.Severity switch
        {
            "critical" => NotificationSeverity.Critical,
            "warning"  => NotificationSeverity.Warning,
            _          => NotificationSeverity.Info,
        };
        return new CategorisedNotification(
            Category: NotificationCategory.Announcement,
            Severity: severity,
            Title: e.Title,
            Body: e.Body,
            StoreId: e.StoreFilter,
            ActionUrl: $"/announcements/{e.AnnouncementId:D}",
            IncludeDrsStaff: true);
    }

    private static string DanishDecision(string decision) => decision switch
    {
        "approved"  => "godkendt",
        "rejected"  => "afvist",
        "withdrawn" => "trukket tilbage",
        _           => decision,
    };
}

/// <summary>
/// Output of <see cref="NotificationCategoryMap.Categorise"/> — the worker-facing representation
/// of one categorised notification before recipient fan-out.
/// </summary>
public sealed record CategorisedNotification(
    NotificationCategory Category,
    NotificationSeverity Severity,
    string Title,
    string Body,
    string? StoreId,
    string? ActionUrl,
    bool IncludeDrsStaff);
