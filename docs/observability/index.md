# Observability — Vores Pant

The observability stack is one place where we deliberately over-invest early: if you can't see the system, you can't safely change it. This doc is the map — the sub-pages are the detail.

## Stack summary

| Layer | Azure service | Resource per env |
|-------|---------------|------------------|
| Metrics, logs, traces ingestion | Log Analytics Workspace (PerGB2018) | `log-vorespant-{env}-we` |
| APM / telemetry SDK target | Application Insights (workspace-based) | `appi-vorespant-{env}-we` |
| Alert routing | Action Groups (P1 + P2) | `ag-vorespant-{env}-p1`, `ag-vorespant-{env}-p2` |
| Alert rules | Azure Monitor metric + log alerts | see [alert-catalog.md](alert-catalog.md) *(COMP-016/TASK-002)* |
| Dashboards | Azure Monitor Workbooks | per service + platform-wide |
| Client-side error reporting | Sentry SaaS | `vorespant-{web|mobile|api}-{env}` projects |
| Log shipping (services) | Serilog + OpenTelemetry → AI exporter | `Vorespant.Observability` |

## Data flow

```
[Container App]  →  stderr/stdout  →  Log Analytics (ContainerAppConsoleLogs / ContainerAppSystemLogs)
       │
       ├──  OpenTelemetry (traces + metrics)  →  Application Insights (workspace-based, lands in same LAW)
       │
       └──  Serilog sinks: Console (compact JSON) + AI   →  AppTraces / AppExceptions

[Azure resource]  →  diagnostic settings  →  Log Analytics (AzureDiagnostics, KeyVaultData, ...)
[PostgreSQL]     →  diagnostic settings  →  Log Analytics (PostgreSQLLogs)
[Service Bus]    →  diagnostic settings  →  Log Analytics (AzureDiagnostics)

[Web / mobile]  →  Sentry (errors)  +  App Insights JS SDK (RUM)  →  Application Insights
```

Single query pane: every log and metric ends up in the same Log Analytics Workspace, so you can `join` container logs against resource diagnostic logs without shipping anything cross-workspace.

## Retention and cost

See [quotas.md](quotas.md) for the per-env ingestion caps and retention split.

## Per-service observability

Each .NET service wires telemetry through the shared `Vorespant.Observability` package. The package:

- Adds OpenTelemetry tracing + metrics with the Azure Monitor exporter
- Sets the Serilog sink for structured logs
- Attaches the correlation enrichers (CorrelationId, UserId, StoreId, Persona, Version)
- Applies the PII filter (`Vorespant.Common.PiiFilter`) as a log event filter — emails, Danish phone numbers, CPR numbers redacted before leaving the process

Services only need:

```csharp
builder.AddVorespantTelemetry("vorespant-api");
```

The extension sits on `IHostApplicationBuilder`, so it works identically for `WebApplicationBuilder` (api, dis-adapter) and `HostApplicationBuilder` (notifications-worker, jobs). The argument is the canonical service name stamped on every log event (`Application`) and OTel span (`service.name`) — keep it stable so dashboards survive refactors.

Behind that one call:

- Serilog host logger with compact JSON to console and an App Insights sink when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set
- PII filter (`Vorespant.Common.PiiFilter`) + correlation enricher (`CorrelationId`, hashed `UserId`, `StoreId`, `Persona`, `Version`)
- Environment enrichers — MachineName, EnvironmentName, Application, Version (GIT_SHA with a managed-assembly fallback)
- OpenTelemetry traces + metrics via `UseAzureMonitor` + manual SQL / Redis instrumentation (`SetDbStatementForText=false` so raw SQL never leaves the process)
- `ICorrelationAccessor` registered as a singleton (`AsyncLocalCorrelationAccessor`)

## Alerts and escalation

- Alert channel: Teams `#vorespant-alerts` (all environments into one channel, tagged by severity)
- P1 pager: PagerDuty Events API v2, routed to the platform on-call rotation
- P2 pager: email to `platform@dansk-retursystem.dk`, triages to the day-owner
- Alert severities and thresholds: [alert-catalog.md](alert-catalog.md) (COMP-016/TASK-002)
- On-call definition: `requirements-workspace/architecture/operations/on-call.md`

## Dashboards

Workbooks shipped with the Bicep:

- **Platform overview** — request rate, error rate, p50/p95/p99 across all services
- **Per-service golden signals** — rate, errors, duration, saturation for each Container App
- **Dependencies** — SQL / Redis / Service Bus / DIS adapter health + latency
- **Business KPIs** — daily active stores, receipt volume, DIS roundtrip success rate *(added in M2)*

Open them in the Azure Portal under *Monitor → Workbooks → Shared*.

## Local development

Local `docker compose` runs services without Application Insights — telemetry goes to stdout in compact JSON (readable by hand). To exercise the AI wiring locally, set `APPLICATIONINSIGHTS_CONNECTION_STRING` from the dev Key Vault:

```bash
export APPLICATIONINSIGHTS_CONNECTION_STRING=$(az keyvault secret show \
  --vault-name kv-vorespant-dev-we \
  --name ApplicationInsights-ConnectionString \
  --query value -o tsv)
docker compose up
```

Traces then appear in the dev App Insights resource within ~60 seconds.
