# Configuration — Vorespant.Jobs

All configuration is loaded from environment variables at startup (plus [`appsettings.json`](../src/Vorespant.Jobs/appsettings.json) for in-image defaults). The job host refuses to start if any required variable is missing.

## Environment variables

| Variable | Type | Required | Default | Description |
|----------|------|----------|---------|-------------|
| `JOB_NAME` | enum | **Yes** | — | Selects which `IJob` runs. Must match one of `master-data-sync`, `kpi-aggregate`, `retention-sweep`, `dis-drift-check`, `dlq-drain`. Injected by ACA Jobs per-job resource. |
| `SQL_CONNECTION` | string | Yes (real-mode jobs) | — | SQL Server connection string. Uses managed-identity token auth — the DB login is granted via `db/migrations` once per env. |
| `SERVICEBUS_CONNECTION` | string | Yes (for `dis-drift-check`, `dlq-drain`) | — | Service Bus connection string. AAD-auth via managed identity. |
| `DIS_BASE_URL` | string (URL) | Yes (for `master-data-sync`, `dis-drift-check`) | — | Internal FQDN of the DIS adapter Container App (e.g. `https://vorespant-dis-adapter-prod-we.internal.<env>.azurecontainerapps.io`). |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | string | Yes (prod) | empty | Disables OTel exporter when blank. Required in every deployed env. |
| `SENTRY_DSN` | string | No | empty | Optional Sentry integration for unhandled exceptions. |
| `GIT_SHA` | string | No | `local` | Stamped as `service.version` on every trace + log event. Baked into the image at build time by CI. |
| `DOTNET_EnableDiagnostics` | bool | No | `0` | Disable the .NET runtime event pipe to keep the image light. |

## `appsettings.json` keys

The `Jobs` section binds to [`JobOptions`](../src/Vorespant.Jobs/JobOptions.cs) and controls the dispatcher:

```json
{
  "Jobs": {
    "DefaultTimeoutSeconds": 1800,
    "Overrides": {
      "master-data-sync": { "TimeoutSeconds": 2700 },
      "kpi-aggregate":    { "TimeoutSeconds":  900 },
      "retention-sweep":  { "TimeoutSeconds": 2700 },
      "dis-drift-check":  { "TimeoutSeconds":  300 }
    }
  }
}
```

| Key | Default | Description |
|-----|---------|-------------|
| `Jobs:DefaultTimeoutSeconds` | `1800` | Fallback timeout when a job has no entry in `Overrides`. Maximum useful value is **3 600 s** because ACA Jobs Consumption plan enforces a 1-hour wall-clock limit per invocation. |
| `Jobs:Overrides:<job-name>:TimeoutSeconds` | — | Per-job timeout in seconds. Non-positive values collapse to the default — that guards against typos silently disabling the timeout. Keys are case-insensitive. |

## Environment overrides

In production the per-job timeout can be tuned without a code change by setting the matching environment variable on the ACA Job resource itself:

```
Jobs__Overrides__master-data-sync__TimeoutSeconds=3000
```

.NET configuration's double-underscore syntax binds the env var into the same JSON shape.

## Local development

A local run with just a `JOB_NAME` and no Azure dependencies still works — the DIS / SQL / Service Bus ports will fall back to stub mode (where applicable) and the dispatcher logs `[stub]` lines. That keeps `dotnet run -- master-data-sync` usable without provisioning the full stack.

```bash
# From repo root
JOB_NAME=master-data-sync dotnet run --project services/jobs/src/Vorespant.Jobs
```
