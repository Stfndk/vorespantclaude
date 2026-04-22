# Messaging — Vores Pant

Async event flow is carried by **Azure Service Bus** (topics + subscriptions)
and the **`Vorespant.Messaging`** shared library. The library enforces two
non-negotiables that make event-driven code safe to operate:

1. **Transactional outbox** — domain events are written atomically with the
   SQL transaction that produced them; a hosted dispatcher ships them to
   Service Bus asynchronously. No ghost events. No lost events on a crash
   between COMMIT and SendMessageAsync.
2. **At-least-once + idempotent handlers** — consumers dedup on `MessageId`
   using a Redis SET NX; Service Bus duplicate detection is the second line
   of defence; handler logic remains naturally idempotent because neither
   guard is perfect under outage.

## Per-environment footprint

| Environment | Namespace                        | Tier     | PE (once VNet lands)                                |
|-------------|----------------------------------|----------|------------------------------------------------------|
| dev         | `sb-vorespant-dev-we`            | Standard | `privatelink.servicebus.windows.net` / sub-group `namespace` |
| staging     | `sb-vorespant-staging-we`        | Standard | same                                                 |
| prod        | `sb-vorespant-prod-we`           | Standard | same                                                 |

`disableLocalAuth: true` and `publicNetworkAccess: Disabled` everywhere —
connections come from Container Apps with Managed Identity + the
`Azure Service Bus Data Sender` / `Data Receiver` role on the namespace.

## Topics and subscriptions

| Topic                   | Subscribers                                | TTL  | Dedup window | Max delivery |
|-------------------------|--------------------------------------------|------|--------------|--------------|
| `notifications`         | `notifications-worker`                      | 14 d | 10 min       | 10           |
| `rvm-events`            | `jobs`, `notifications-worker`              | 14 d | 10 min       | 10           |
| `visit-events`          | `notifications-worker`, `jobs`              | 14 d | 10 min       | 10           |
| `integration-events`    | `api`, `jobs`                               | 14 d | 10 min       | 10           |

Each subscription's DLQ is auto-created by Service Bus; it receives messages
that exceed max-delivery or that handlers dead-letter explicitly. The
observability module's `servicebus-dlq-nonzero` alert fires at Sev 2 (prod)
or Sev 3 (non-prod) when any subscription has dead-lettered messages.

## Publishing flow (outbox)

Application code publishes through `IMessagePublisher.EnqueueAsync`. The
call is *enlisted in the caller's SQL transaction*:

```csharp
// Inside a unit-of-work / command handler
using var conn = await _sqlFactory.CreateAsync(ct);
using var tx = conn.BeginTransaction();

await _visitRepo.InsertAsync(newVisit, tx);
await _publisher.EnqueueAsync(
    topic: "visit-events",
    message: new VisitCreated(newVisit.Id, newVisit.StoreId, newVisit.OccurredAt),
    connection: conn,
    transaction: tx,
    ct: ct);

tx.Commit();
```

Under the hood this inserts a row into `dbo.OutboxMessages`:

| Column            | Type            | Notes                                           |
|-------------------|------------------|-------------------------------------------------|
| `Id`              | `BIGINT IDENTITY` | PK, monotonic ordering                          |
| `Topic`           | `NVARCHAR(128)`  | Service Bus topic name                          |
| `MessageId`       | `CHAR(32)`       | GUID (N-format), Service Bus dedup key; UNIQUE  |
| `Body`            | `NVARCHAR(MAX)`  | Serialised envelope JSON                        |
| `OccurredAt`      | `DATETIMEOFFSET(3)` | Producer's business timestamp                |
| `EventType`       | `NVARCHAR(200)`  | CLR type name of the payload                    |
| `CorrelationId`   | `NVARCHAR(64)`   | Flows through logs end-to-end                   |
| `PublishedAt`     | `DATETIMEOFFSET(3)` | NULL = pending; set when shipped to SB       |
| `FailedAttempts`  | `INT`            | Bumped on each transient failure                |
| `LastFailureReason` | `NVARCHAR(1000)` | Truncated exception message                  |
| `LastFailedAt`    | `DATETIMEOFFSET(3)` | Timestamp of last failure                    |
| `CreatedAt`       | `DATETIMEOFFSET(3)` | Row insert time                              |

The `IX_OutboxMessages_Pending` filtered index keeps dispatcher reads O(N) by
only indexing rows where `PublishedAt IS NULL`.

## OutboxDispatcher

A `BackgroundService` in every replica. The dispatcher:

1. Tries to take a Redis SET NX lease (`vp:{env}:outbox-dispatcher:{service}`)
   with a 30-second TTL.
2. If it owns the lease, selects up to 50 pending rows (with
   `READPAST, UPDLOCK, ROWLOCK`) ordered by `Id`.
3. Publishes each row to its topic using a shared `ServiceBusClient` +
   cached per-topic `ServiceBusSender`.
4. Marks successful rows `PublishedAt = SYSUTCDATETIME()`.
5. Bumps `FailedAttempts` on failures. Transient failures are implicit retries;
   a non-transient failure sits until an operator investigates (the row
   accumulates attempts; DLQ alerts escalate when Service Bus ultimately
   dead-letters duplicates).

Because `MessageId` is the Service Bus duplicate-detection key, retrying an
outbox row after a partial failure is safe — Service Bus collapses the dupe
inside the 10-minute detection window.

When Redis is down the lease call degrades to "lease granted" and every
replica may publish concurrently; Service Bus dedup catches it. Correctness is
preserved; efficiency takes a temporary hit.

## Consuming — ServiceBusProcessorHost

Handlers implement `IMessageHandler<TPayload>`:

```csharp
public sealed class VisitCreatedHandler : IMessageHandler<VisitCreated>
{
    private readonly INotificationService _notifications;
    public VisitCreatedHandler(INotificationService notifications) => _notifications = notifications;

    public Task HandleAsync(VisitCreated payload, MessageEnvelope envelope, CancellationToken ct) =>
        _notifications.QueueWelcomeAsync(payload.StoreId, envelope.CorrelationId, ct);
}
```

Each service that subscribes to a topic registers one `ServiceBusProcessorHost`
subclass per subscription:

```csharp
internal sealed class VisitEventsHost : ServiceBusProcessorHost
{
    public VisitEventsHost(/* ctor args */) : base(/* passthrough */) { }
    protected override string TopicName => "visit-events";
    protected override string SubscriptionName => "notifications-worker";
    protected override int MaxConcurrentCalls => 8;
}
```

DI wiring:

```csharp
services
    .AddVorespantCache(configuration)
    .AddVorespantMessagingPublisher(configuration)
    .AddMessageHandler<VisitCreatedHandler, VisitCreated>()
    .AddHostedService<VisitEventsHost>();
```

### Delivery guarantees

* **At-least-once.** Retriable handler failures call `AbandonMessageAsync`;
  Service Bus redelivers until max-delivery (10), then auto-DLQ.
* **Dedup window.** Before the handler runs, the host does a Redis
  `SET NX PX` on `vp:{env}:msg-dedup:{MessageId}` with a 1-hour TTL. Duplicates
  are completed without re-invoking the handler.
* **Explicit dead-letter.** Throw `NonRetriableMessageException(reason, message)`
  from a handler to dead-letter the message with a visible reason (e.g.
  `invalid-payload`, `entity-not-found`).
* **Dispatch safety.** If no `IMessageHandler<T>` is registered for the
  envelope's `EventType`, the host dead-letters with reason `no-handler` —
  it never loops on an unhandled type.

## Envelope shape

Every published message is a `MessageEnvelope`:

```json
{
  "messageId": "0c2f8b2f9e5d4b7290a1f1b2f3a4b5c6",
  "eventType": "VisitCreated",
  "occurredAt": "2026-04-21T14:12:33.128+00:00",
  "correlationId": "9f1a3c...",
  "producer": "vorespant-api",
  "payload": { /* typed payload */ }
}
```

The envelope's `MessageId` is stamped onto the Service Bus message's
`MessageId`, `CorrelationId` onto `CorrelationId`, and `EventType` onto
`Subject`. This means the portal's message explorer shows the semantic shape
of the traffic without cracking the body open.

## Operational model

### Runbooks
* **Drain DLQ** — `az servicebus topic subscription show --entity ... --name {sub}/$DeadLetterQueue`
  pulls the count; use Service Bus Explorer to re-queue or purge once the
  root cause is fixed. Document the reason in the incident runbook.
* **Stuck outbox row** — `SELECT TOP(20) Id, Topic, FailedAttempts, LastFailureReason`
  from `dbo.OutboxMessages WHERE FailedAttempts > 0 AND PublishedAt IS NULL`.
  Fix the underlying issue (missing topic, RBAC, etc.); the next tick will
  retry.
* **Reset a replica that lost its lease** — the lease auto-expires in 30 s;
  restart the replica if you need immediate resumption on a different pod.

### Observability
Every message path emits:
* `Outbox row enqueued` (Debug) at publish.
* `Outbox row {Id} published to {Topic}` (Debug) at successful ship.
* `Transient Service Bus failure publishing outbox row` (Warn).
* `Non-retriable failure publishing outbox row` (Error).
* On the consumer: handler start/success/fail with
  `MessageId`, `EventType`, `CorrelationId`, `Topic`, `Subscription` in
  the logging scope.

Metrics surface through the built-in Service Bus namespace metrics
(`IncomingMessages`, `OutgoingMessages`, `DeadletteredMessages`,
`ActiveMessages`) and the `alert-{namespace}-dlq-nonzero` metric alert.

## References
* [`infra/modules/servicebus.bicep`](../../infra/modules/servicebus.bicep)
* [`services/shared/Vorespant.Messaging/`](../../services/shared/Vorespant.Messaging/)
* [V0003 migration — OutboxMessages table](../../db/migrations/V0003__outbox_table.sql)
* [ADR-006: Transactional outbox for Service Bus](../adr/ADR-006-transactional-outbox.md) *(to be written)*
