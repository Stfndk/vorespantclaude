# Vorespant.Notifications.Worker

Background service that turns domain events into multi-channel user notifications. Implemented as
a .NET 8 `Microsoft.Extensions.Hosting` Worker and deployed to Azure Container Apps (min replicas
1, max 5, scaled on Service Bus queue length).

## What it does

Two pipelines run side-by-side inside a single process.

**Pipeline A — Event → Inbox fan-out (the new stage).**
One `BackgroundService` per Service Bus topic subscribes to domain events emitted by the main API
via the transactional outbox. For each event:

1. The event is mapped to a GAP-007 category, severity, da-DK title, and body
   (`FanOut/NotificationCategoryMap.cs`).
2. The recipient set is resolved against `vp.UserStoreAccess` and `vp.UserRole`
   (`FanOut/DapperRecipientResolver.cs`).
3. One row per recipient is upserted into `vp.Notification` using a SQL `MERGE` keyed on
   `(UserId, SourceTopic, SourceMessageId)` — replays are safe
   (`Inbox/DapperInboxWriter.cs`).
4. One `NotificationMessage` per recipient is re-emitted onto the shared `notifications` queue for
   per-channel dispatch (`FanOut/ServiceBusDispatchQueue.cs`).

**Pipeline B — Notification → Channel dispatch (pre-existing).**
The existing `ServiceBusNotificationProcessor` consumes the `notifications` queue, resolves each
user's channel preferences, and hands the message to `NotificationDispatcher`, which calls every
enabled `INotificationChannel` (push / email / SMS) in parallel.

```
API outbox ─► topic(s) ─► TopicSubscriber<T> ─► EventFanOutService
                                                   ├─ IRecipientResolver ── SQL
                                                   ├─ IInboxWriter ──────── SQL
                                                   └─ IDispatchQueue ────── Service Bus queue
                                                                              │
                                    ServiceBusNotificationProcessor ◄─────────┘
                                           └─ NotificationDispatcher ─► FCM / ACS email / ACS SMS
```

## Topics consumed

| Topic | Subscription | Event | Category (GAP-007) |
|-------|--------------|-------|--------------------|
| `approval-events` | `notifications-worker` | `ApprovalDecided` | ApprovalDecision |
| `visit-events` | `notifications-worker` | `VisitStateChanged` | VisitUpdate |
| `servicecase-events` | `notifications-worker` | `ServiceCaseStateChanged` | ServiceCase |
| `rvm-events` | `notifications-worker` | `RvmResetCompleted` | RvmAlert |
| `announcement-events` | `notifications-worker` | `AnnouncementPublished` | Announcement |

Each subscription uses a single shared name (`notifications-worker`) so replicas share the load
via Service Bus's native competing-consumer model. `MaxConcurrentCalls = 10`, `PrefetchCount = 20`
per subscriber — tune in the subclass override if a topic needs different throughput.

## Idempotency

Three layers, none optional:

1. **Inbox.** SQL `MERGE` with unique key `(UserId, SourceTopic, SourceMessageId)` — a replay
   inserts zero rows.
2. **Dispatch NotificationId.** Built as `"{topic}:{messageId}:{userId}"` — deterministic. The
   downstream channel dispatcher de-dupes on this id.
3. **Service Bus message id.** The dispatch sender sets `ServiceBusMessage.MessageId = NotificationId`
   so Service Bus's native duplicate detection window (on the `notifications` queue) catches any
   same-second retry.

## Poison messages

`TopicSubscriber` dead-letters the Service Bus message when deserialisation throws `JsonException`
(corrupt payload) or when the event shape fails `NotificationCategoryMap`'s `ArgumentException`
check (unknown event type). Every other exception is treated as transient: the message is
abandoned and Service Bus redelivers. After 10 redeliveries Service Bus dead-letters it
automatically.

## Observability

Every message handler opens a Serilog scope with `CorrelationId`, `Topic`, and `MessageId`. The
service emits the usual OpenTelemetry traces via `Vorespant.Observability` — one span per
`FanOutAsync` call with the event type, recipient count, and new-insert count as span attributes.

## Related docs

- `docs/configuration.md` — environment variables reference
- `docs/subscriptions.md` — topic/subscription naming, provisioning, tuning
- `docs/event-schemas.md` — payload shapes published by the API
