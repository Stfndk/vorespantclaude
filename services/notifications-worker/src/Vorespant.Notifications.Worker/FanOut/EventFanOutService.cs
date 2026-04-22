using Microsoft.Extensions.Logging;
using Vorespant.Common;
using Vorespant.Notifications.Worker.Events;
using Vorespant.Notifications.Worker.Inbox;
using Vorespant.Notifications.Worker.Models;
using Vorespant.Notifications.Worker.Preferences;

namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// Orchestrates the three steps that every topic subscriber performs on an inbound domain event:
/// 1) categorise the event (title, body, severity, inbox category),
/// 2) resolve which users should receive it,
/// 3) upsert one inbox row per user and emit one <see cref="NotificationMessage"/> per user onto
///    the shared <c>notifications</c> queue for per-channel dispatch (push/email/SMS).
///
/// Idempotency is carried through to the inbox writer via the supplied <c>sourceMessageId</c>
/// (the Service Bus message id). Replayed messages produce zero new inbox rows and re-emit the
/// per-channel messages, which themselves de-dupe downstream on <see cref="NotificationMessage.NotificationId"/>.
/// </summary>
public interface IEventFanOutService
{
    /// <summary>
    /// Fans out the event. Returns the number of inbox rows newly inserted (0 on a replay).
    /// </summary>
    Task<int> FanOutAsync(object domainEvent, string sourceTopic, string sourceMessageId, CancellationToken ct);
}

/// <inheritdoc cref="IEventFanOutService"/>
public sealed class EventFanOutService : IEventFanOutService
{
    private readonly IRecipientResolver _recipients;
    private readonly IInboxWriter _inbox;
    private readonly IDispatchQueue _dispatchQueue;
    private readonly IClock _clock;
    private readonly ILogger<EventFanOutService> _logger;

    /// <summary>
    /// Creates a new fan-out service bound to the supplied ports.
    /// </summary>
    public EventFanOutService(
        IRecipientResolver recipients,
        IInboxWriter inbox,
        IDispatchQueue dispatchQueue,
        IClock clock,
        ILogger<EventFanOutService> logger)
    {
        _recipients = recipients;
        _inbox = inbox;
        _dispatchQueue = dispatchQueue;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<int> FanOutAsync(object domainEvent, string sourceTopic, string sourceMessageId, CancellationToken ct)
    {
        var categorised = NotificationCategoryMap.Categorise(domainEvent);
        var context = BuildContext(domainEvent, categorised);
        var recipients = await _recipients.ResolveAsync(context, ct).ConfigureAwait(false);

        if (recipients.Count == 0)
        {
            _logger.LogInformation(
                "No recipients resolved for {EventType} from {Topic}/{MessageId} — skipping fan-out.",
                context.EventType, sourceTopic, sourceMessageId);
            return 0;
        }

        var now = _clock.UtcNow;
        var rows = new List<InboxRow>(recipients.Count);
        foreach (var userId in recipients)
        {
            rows.Add(new InboxRow(
                Id: Guid.NewGuid(),
                UserId: userId,
                Category: categorised.Category,
                Severity: categorised.Severity,
                Title: categorised.Title,
                Body: categorised.Body,
                StoreId: categorised.StoreId,
                SourceTopic: sourceTopic,
                SourceMessageId: sourceMessageId,
                ActionUrl: categorised.ActionUrl,
                CreatedAtUtc: now));
        }

        var inserted = await _inbox.UpsertManyAsync(rows, ct).ConfigureAwait(false);

        // Emit one dispatch message per recipient so the existing NotificationDispatcher can
        // resolve their channel prefs and send push/email/SMS. The NotificationId is stable per
        // (sourceTopic, sourceMessageId, userId) so downstream replays de-dupe.
        foreach (var row in rows)
        {
            var dispatch = new NotificationMessage(
                NotificationId: StableNotificationId(sourceTopic, sourceMessageId, row.UserId),
                ContactId: row.UserId,
                // Emit the GAP-007 Danish preference-category (e.g. "alarmer", "godkendelser")
                // so NotificationDispatcher can look it up directly in vp.NotificationPreferences
                // without having to map through the worker's internal enum names.
                Category: categorised.Category.ToPreferenceCategory(),
                Severity: MapSeverityToChannel(categorised.Severity),
                Title: categorised.Title,
                Body: categorised.Body,
                Data: new Dictionary<string, string>
                {
                    ["sourceTopic"] = sourceTopic,
                    ["sourceMessageId"] = sourceMessageId,
                    ["actionUrl"] = categorised.ActionUrl ?? string.Empty,
                    ["storeId"] = categorised.StoreId ?? string.Empty,
                },
                QueuedAtUtc: now);
            await _dispatchQueue.EnqueueAsync(dispatch, ct).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Fanned out {EventType} from {Topic}/{MessageId}: {Recipients} recipients, {Inserted} new inbox rows.",
            context.EventType, sourceTopic, sourceMessageId, recipients.Count, inserted);

        return inserted;
    }

    private static RecipientContext BuildContext(object domainEvent, CategorisedNotification categorised)
        => domainEvent switch
        {
            DomainEvents.ApprovalDecided e => new RecipientContext(
                EventType: "approval-decided",
                StoreId: e.StoreId,
                RaisedByUserId: e.RaisedByUserId,
                AssignedToUserId: null,
                DecidedByUserId: e.DecidedByUserId,
                AudienceRoles: null,
                IncludeDrsStaff: categorised.IncludeDrsStaff),
            DomainEvents.VisitStateChanged e => new RecipientContext(
                EventType: "visit-state-changed",
                StoreId: e.StoreId,
                RaisedByUserId: e.RequestedByUserId,
                AssignedToUserId: null,
                DecidedByUserId: null,
                AudienceRoles: null,
                IncludeDrsStaff: categorised.IncludeDrsStaff),
            DomainEvents.ServiceCaseStateChanged e => new RecipientContext(
                EventType: "servicecase-state-changed",
                StoreId: e.StoreId,
                RaisedByUserId: e.RaisedByUserId,
                AssignedToUserId: e.AssignedToUserId,
                DecidedByUserId: null,
                AudienceRoles: null,
                IncludeDrsStaff: categorised.IncludeDrsStaff),
            DomainEvents.RvmResetCompleted e => new RecipientContext(
                EventType: "rvm-reset-completed",
                StoreId: e.StoreId,
                RaisedByUserId: e.PerformedByUserId,
                AssignedToUserId: null,
                DecidedByUserId: null,
                AudienceRoles: null,
                IncludeDrsStaff: categorised.IncludeDrsStaff),
            DomainEvents.AnnouncementPublished e => new RecipientContext(
                EventType: "announcement-published",
                StoreId: e.StoreFilter,
                RaisedByUserId: null,
                AssignedToUserId: null,
                DecidedByUserId: null,
                AudienceRoles: e.Audience,
                IncludeDrsStaff: categorised.IncludeDrsStaff),
            _ => throw new ArgumentException($"Unsupported event type: {domainEvent.GetType().FullName}", nameof(domainEvent)),
        };

    private static string MapSeverityToChannel(NotificationSeverity sev) => sev switch
    {
        NotificationSeverity.Critical => "critical",
        NotificationSeverity.Warning  => "warning",
        _                             => "info",
    };

    private static string StableNotificationId(string topic, string messageId, string userId)
        => $"{topic}:{messageId}:{userId}";
}
