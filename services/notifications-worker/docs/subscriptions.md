# Topic subscriptions

The notifications worker consumes five Service Bus **topics**. Each topic has a single shared
subscription named `notifications-worker`. Replicas of the worker compete for messages on the
subscription (Service Bus's native competing-consumer pattern), so horizontal scale just works.

## Topology

```
approval-events     ──► subscription(notifications-worker) ──► ApprovalEventsSubscriber
visit-events        ──► subscription(notifications-worker) ──► VisitEventsSubscriber
servicecase-events  ──► subscription(notifications-worker) ──► ServiceCaseEventsSubscriber
rvm-events          ──► subscription(notifications-worker) ──► RvmEventsSubscriber
announcement-events ──► subscription(notifications-worker) ──► AnnouncementEventsSubscriber

                                                                    │
                                              (all five) ───────────┤
                                                                    ▼
                                                          EventFanOutService
                                                                    │
                                                     ┌──────────────┼──────────────┐
                                                     ▼              ▼              ▼
                                            IRecipientResolver  IInboxWriter  IDispatchQueue
                                                  (SQL)            (SQL)     (ServiceBus queue)
```

## Provisioning

Topics, subscriptions, and the `notifications` queue are defined in `infra/modules/servicebus.bicep`
and wired per environment from `infra/environments/{dev,staging,prod}/main.bicep`. The
subscription filter is the default "accept all" — the worker subscribes to every message
published on the topic and filters in-process.

Key Bicep properties to keep in sync with the code:

| Property | Value | Why |
|----------|-------|-----|
| `maxDeliveryCount` | 10 | Matches `ServiceBusProcessorOptions` retry budget; after 10 the message is DLQ'd. |
| `defaultMessageTimeToLive` | `P14D` | Two-week TTL — long enough to survive a holiday-weekend outage. |
| `deadLetteringOnMessageExpiration` | `true` | Expired messages go to DLQ, not dropped. |
| `requiresDuplicateDetection` (topic) | `true` | API outbox sets `MessageId` deterministically from the domain-event id. |
| `duplicateDetectionHistoryTimeWindow` | `PT10M` | 10-minute dedup window matches API outbox retry SLO. |
| `lockDuration` (subscription) | `PT60S` | Worker processes within seconds; 60s gives SQL-slowness headroom. |

## Subscription base class

All five subscribers extend `Processing/TopicSubscriber<TEvent>` and override only the topic name:

```csharp
public sealed class ApprovalEventsSubscriber : TopicSubscriber<DomainEvents.ApprovalDecided>
{
    // ...
    protected override string TopicName => "approval-events";
}
```

Overridable knobs (with defaults):

| Override | Default | When to change |
|----------|---------|----------------|
| `SubscriptionName` | `notifications-worker` | Never — if you change it you'll orphan the old subscription and lose messages in flight. |
| `MaxConcurrentCalls` | 10 | Bump for announcements if a single publish causes >10k fan-out (bottleneck at SQL). |
| `PrefetchCount` | 20 | Set to 0 for debugging — makes lock expiry behaviour easier to reason about. |

## Error handling per message

| Exception | Action | Rationale |
|-----------|--------|-----------|
| `JsonException` | `DeadLetterMessageAsync("DeserialisationFailed")` | Corrupt payload — no amount of retry will help. |
| `ArgumentException` | `DeadLetterMessageAsync("UnsupportedEventType")` | The event shape is unknown to `NotificationCategoryMap`. Investigate the publisher. |
| `OperationCanceledException` | rethrown | Host shutdown — let the processor drain gracefully. |
| anything else | `AbandonMessageAsync` | Treated as transient. Service Bus redelivers; delivery count increments. |

Dead-lettered messages are visible on `[topic]/Subscriptions/notifications-worker/$DeadLetterQueue`
in the Azure Portal. See `runbook:notifications-poison-messages.md` for triage.

## Observability & dashboards

- **Log Analytics** — `AppTraces` filter `Properties.Topic == "approval-events"` for per-topic
  streams.
- **App Insights** — the `FanOut` span holds `event.type`, `recipients.count`, and
  `inbox.inserted` as attributes. Use them to build a fan-out throughput workbook.
- **Alerts** — an Azure Monitor alert fires if DLQ depth on any subscription exceeds 10
  (configured in `infra/modules/monitor-alerts.bicep`).
