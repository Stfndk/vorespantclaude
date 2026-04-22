# Health endpoints

Three endpoints, all anonymous, all under the default routing group:

## GET /health/live

Liveness probe. Returns `200 { "status": "live" }` while the process is running. Used as both the ACA liveness probe and the startup probe — a replica is considered "starting" until this call succeeds.

## GET /health/ready

Readiness probe. Runs the subset of checks tagged with `ready`:

- `sql` — Azure SQL round-trip (`AspNetCore.HealthChecks.SqlServer`). Skipped when `SQL_CONNECTION` is empty.
- `redis` — Redis PING (`AspNetCore.HealthChecks.Redis`). Skipped when `REDIS_CONNECTION` is empty.
- `servicebus` — Service Bus queue peek (`AspNetCore.HealthChecks.AzureServiceBus`), authenticated via the user-assigned managed identity. Skipped when either `SERVICEBUS_FQNS` or `SERVICEBUS_OUTBOX_QUEUE` is empty.

Responses:

| Status | Body | Meaning |
|--------|------|---------|
| 200 | `{ "status": "Healthy", "totalDurationMs": …, "checks": [...] }` | All readiness checks healthy (or skipped). |
| 503 | Same shape, individual entries show which check failed | At least one dependency is unreachable. ACA pulls the replica out of rotation within ~10 s. |

Failure `description` fields are surfaced in the response body for operators — stack traces are not (they go to App Insights + Sentry).

## GET /health

Human-readable overview. Returns:

```json
{
  "status": "Healthy",
  "version": "a1b2c3d",
  "uptime": "0.00:03:27",
  "timestamp": "2026-04-21T13:00:00+00:00",
  "checks": [ { "name": "sql", "status": "Healthy", "durationMs": 12 } ]
}
```

`version` reads the `GIT_SHA` environment variable injected by CI (`local` when unset). `uptime` is measured from process start.

## Probe wiring

The ACA bicep module `infra/modules/container-app.bicep` registers:

| Probe | Path | Interval | Failure threshold |
|-------|------|----------|-------------------|
| Liveness | `/health/live` | 30 s | 3 |
| Readiness | `/health/ready` | 10 s | 3 |
| Startup | `/health/live` | 5 s | 30 |
