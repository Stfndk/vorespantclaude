# Jobs — catalogue

Each job is a class that implements [`IJob`](../src/Vorespant.Jobs/IJob.cs). The dispatcher selects which one runs via the `JOB_NAME` environment variable injected by ACA Jobs.

## Dispatcher contract

The dispatcher is defined in [`JobRunner`](../src/Vorespant.Jobs/JobRunner.cs) and enforces a strict exit-code contract:

| Exit code | Meaning | ACA Jobs behaviour |
|-----------|---------|--------------------|
| `0` | Job ran to completion successfully | Success, no retry |
| `1` | Job threw, timed out, or was aborted by host shutdown | Retried per backoff policy |
| `2` | `JOB_NAME` missing or unknown | **Not** retried — this is a misconfiguration, not a runtime failure |

A job run is expected to be **idempotent**. ACA Jobs retries failures up to the policy max, and the same CRON tick can fire twice during an infrastructure rollover — every job must tolerate running again with the same inputs.

The per-job timeout defaults to 30 minutes and is overridable in [`appsettings.json`](../src/Vorespant.Jobs/appsettings.json) under the `Jobs:Overrides` map, e.g.:

```json
{
  "Jobs": {
    "DefaultTimeoutSeconds": 1800,
    "Overrides": {
      "master-data-sync": { "TimeoutSeconds": 2700 }
    }
  }
}
```

If a job exceeds its timeout, the dispatcher cancels the `CancellationToken` passed into `IJob.RunAsync` and records a `timeout` outcome on the `jobs_runs_total` counter. Jobs must cooperate with the token — long blocking work without a cancellation check will run past the deadline.

## Catalogue

### `master-data-sync`

- **Purpose**: Pull the canonical chain / store / SKU master data from DIS (Navision) and upsert it into SQL (`vp.Chain`, `vp.Store`, `vp.Sku`).
- **Schedule (UTC)**: `0 0 * * *` — 00:00 every day (02:00 Copenhagen winter, 02:00 CEST summer).
- **Timeout**: 2 700 s (45 min) — DIS Navision queries can be slow on month-end.
- **Inputs**: DIS adapter endpoints `/navision/chains`, `/navision/stores`, `/navision/skus`.
- **Side effects**: `MERGE` statements against SQL; emits `MasterDataSync.Completed` event on success.
- **Idempotency**: Pure upsert by natural key (chain number, store DIS-ID, SKU GTIN). Safe to re-run.
- **Stub status**: Today the DIS adapter runs in stub mode; the job logs a `[stub]` line and exits 0. Replaced with real calls once COMP-007 TASK-002 lands in staging with the DIS sandbox.

### `kpi-aggregate`

- **Purpose**: Pre-aggregate yesterday's visit outcomes into the `vp.KpiDaily` rollup table that the KPI dashboard queries.
- **Schedule (UTC)**: `15 0 * * *` — 00:15 every day (runs 15 min after `master-data-sync` so it sees the freshest store roster).
- **Timeout**: 900 s (15 min) — window query over `vp.Visit` partitioned by day.
- **Inputs**: `vp.Visit` for `created_at >= yesterday 00:00 and < today 00:00` in Europe/Copenhagen.
- **Side effects**: `INSERT ... ON CONFLICT UPDATE` into `vp.KpiDaily`.
- **Idempotency**: Keyed on (store_id, visit_date). Re-running overwrites the day's row with the same values.

### `retention-sweep`

- **Purpose**: GDPR retention. Deletes or anonymises personal data beyond the configured retention window (2 years for completed service cases, 5 years for audit entries, etc.) and nudges blob lifecycle rules on the `attachments` container.
- **Schedule (UTC)**: `30 1 * * 0` — 01:30 every Sunday (02:30 Copenhagen winter, 03:30 CEST summer).
- **Timeout**: 2 700 s (45 min) — bulk deletes on large tables.
- **Inputs**: Retention policy from `vp.RetentionPolicy` config table.
- **Side effects**: Deletes rows from `vp.AuditLog`, `vp.Visit`, `vp.ServiceCase`, etc.; writes a `vp.RetentionRun` audit row.
- **Idempotency**: Each sweep is scoped to rows strictly older than the policy cut-off, so re-running within the same week deletes no additional rows.

### `dis-drift-check`

- **Purpose**: Compare the locally cached master data against DIS's current fingerprint (store count + last-modified watermark). Emit a `MasterData.DriftDetected` event on the `master-data-events` topic when drift is seen so the notifications worker can page DRS ops.
- **Schedule (UTC)**: `0 * * * *` — every hour.
- **Timeout**: 300 s (5 min) — a cheap hash query over a few thousand rows.
- **Inputs**: DIS adapter `/navision/chains/fingerprint`, `vp.Store` local fingerprint view.
- **Side effects**: Event publish on drift. No DB writes otherwise.
- **Idempotency**: Pure read. Repeated runs during a drift produce repeated events (the consumer de-duplicates by `drift_fingerprint` within a 24-hour window).

### `dlq-drain`

- **Purpose**: Re-queue messages sitting in the notifications DLQ back onto their origin queue after a transient outage has been resolved. **Not scheduled** — triggered on demand by the on-call engineer after acknowledging the `ServiceBus.DLQ.DepthHigh` alert.
- **Trigger**: Manual (`az containerapp job start --name vorespant-jobs-<env>-we --yaml job-dlq-drain.yaml`) or via Event Grid subscription on the alert.
- **Timeout**: 1 800 s (30 min, default).
- **Inputs**: DLQ messages from the `notifications` queue.
- **Side effects**: Moves each DLQ message back to the active queue.
- **Idempotency**: Service Bus preserves the message-id; duplicate delivery is handled by the `outbox` dedup table in the notifications worker.
- **Why not scheduled**: A recurring drain would mask a real DLQ root cause. Manual runs force a human to look at _why_ messages dead-lettered before unblocking them.

## Adding a new job

1. Implement `IJob` in `services/jobs/src/Vorespant.Jobs/Jobs/`. The `Name` property is the `JOB_NAME` value ACA Jobs will pass in.
2. Register the implementation in `Program.cs`: `builder.Services.AddSingleton<IJob, YourJob>();`.
3. Add a dispatch test in `Vorespant.Jobs.UnitTests/JobDispatchTests.cs`.
4. Add an entry to this file describing schedule, timeout, inputs, side effects, and idempotency.
5. In `infra/modules/aca-job.bicep` / the per-env wrapper, add a new `Microsoft.App/jobs` resource with the desired CRON expression and wire its secrets.
6. Run `dotnet test services/jobs/tests/Vorespant.Jobs.UnitTests` to confirm the dispatcher picks it up.
