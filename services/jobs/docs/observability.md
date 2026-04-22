# Observability — Vorespant.Jobs

The jobs service emits structured logs + distributed traces + custom metrics exactly like every other backend service in the estate. One call to `builder.AddVorespantTelemetry("vorespant-jobs")` wires up Serilog (JSON console + App Insights sink), OpenTelemetry traces (via Azure Monitor distro), and the `ICorrelationAccessor` singleton that stamps every log line with a correlation id.

## Log shape

Every log event carries at minimum:

| Property | Source | Example |
|----------|--------|---------|
| `@t` | Serilog | `2026-04-22T00:00:04.2311891Z` |
| `@m` | Serilog | `Job completed. Name=kpi-aggregate RunId=a3f... DurationMs=48213` |
| `@l` | Serilog | `Information` |
| `Application` | Enricher | `vorespant-jobs` |
| `Version` | Enricher | `5af2f40` (GIT_SHA) |
| `CorrelationId` | `CorrelationEnricher` | `job-kpi-aggregate-a3f1c6...` |
| `Job` | `BeginScope` | `kpi-aggregate` |
| `JobRunId` | `BeginScope` | `a3f1c6ab0e734c91b...` |

Because [`JobRunner`](../src/Vorespant.Jobs/JobRunner.cs) seeds a fresh correlation context with `CorrelationId = "job-<name>-<run-id>"` before executing the job, every downstream call (SQL, Service Bus, DIS adapter HTTP) propagates the id. You can pivot a single job run end-to-end in App Insights with:

```kql
union traces, dependencies, exceptions
| where cloud_RoleName == "vorespant-jobs"
| where customDimensions.CorrelationId startswith "job-kpi-aggregate-"
| order by timestamp asc
```

## Metrics

The meter is `Vorespant.Jobs` (see [`JobMetrics`](../src/Vorespant.Jobs/JobMetrics.cs)). Two instruments, three outcome tags:

| Instrument | Type | Unit | Tags | What it records |
|------------|------|------|------|-----------------|
| `jobs_runs_total` | Counter<long> | `{runs}` | `job`, `outcome` | One increment per completed run |
| `jobs_duration_ms` | Histogram<double> | `ms` | `job`, `outcome` | Wall-clock duration of the run |

The `outcome` tag values are:

- `success` — `IJob.RunAsync` returned normally. Exit code 0.
- `failure` — the job threw. Exit code 1.
- `timeout` — the dispatcher cancelled after the configured timeout **or** the host terminated (SIGTERM). Exit code 1.

Cardinality stays bounded: four scheduled jobs + one on-demand = five `job` values × three `outcome` values = fifteen series.

### Alerts

Two alert rules in `infra/modules/alerts.bicep` fire off these instruments:

| Alert | Condition | Severity |
|-------|-----------|----------|
| `Jobs.FailureRate.High` | `sum by (job) (rate(jobs_runs_total{outcome!="success"}[15m])) > 0` for any job | P2 — on-call engineer |
| `Jobs.DurationP95.High` | `histogram_quantile(0.95, jobs_duration_ms{job="master-data-sync"}) > 1800000` (30 min) | P3 — Teams only |

A missed job run does not produce a metric — ACA Jobs emits its own `JobExecutionFailed` Azure Monitor signal, which is the source of truth for "did the CRON fire at all".

## Traces

Every job runs under an `Activity` created by the `IJob.RunAsync` invocation (the `AddSqlClientInstrumentation` + `AddHttpClientInstrumentation` wiring in `AddVorespantTelemetry` automatically nest SQL + outbound HTTP spans inside it). The trace id is linked to the `CorrelationId` via the Serilog enricher so a KQL join across `traces ↔ dependencies ↔ exceptions` resolves by either field.

## Kusto cheat sheet

Last 24 hours of job runs, grouped by outcome:

```kql
customMetrics
| where name == "jobs_runs_total"
| where timestamp > ago(24h)
| summarize runs = sum(value) by tostring(customDimensions.job), tostring(customDimensions.outcome)
| order by job asc, outcome asc
```

P50 / P95 duration per job:

```kql
customMetrics
| where name == "jobs_duration_ms"
| where timestamp > ago(7d)
| summarize p50 = percentile(value, 50), p95 = percentile(value, 95)
        by tostring(customDimensions.job)
| order by job asc
```

End-to-end trace for a single run:

```kql
let runId = "a3f1c6ab0e734c91b..."; // from the structured log
union traces, dependencies, exceptions
| where cloud_RoleName == "vorespant-jobs"
| where tostring(customDimensions.JobRunId) == runId
| order by timestamp asc
```
