# Vorespant.Jobs

The `jobs` service is a single container image that contains every scheduled workload for Vores Pant. Each Azure Container Apps (ACA) Job invokes the container with a `JOB_NAME` environment variable; the dispatcher resolves the matching [`IJob`](../src/Vorespant.Jobs/IJob.cs) implementation and executes it to completion, honouring a per-job timeout.

## Why one image, many jobs?

- **Single CI build** — one Dockerfile, one image tag, one pipeline.
- **Shared code** — all jobs pull from the same `Vorespant.Common` / `Vorespant.Data` / `Vorespant.Cache` libraries, and swap to real SQL/DIS clients the moment those services are wired in.
- **Independent schedules** — each ACA Job resource owns its own CRON expression, so jobs that run nightly and jobs that run hourly stay in the same image without interfering with each other.
- **Retry isolation** — an ACA Job failure retries only that job; other jobs keep running on their own schedules.

## Job catalogue

See [`jobs.md`](jobs.md) for the full list. At a glance:

| `JOB_NAME` | Schedule (UTC) | Copenhagen time | Purpose |
|------------|----------------|-----------------|---------|
| `master-data-sync` | `0 0 * * *` | 02:00 winter / 02:00 summer | Pull chains/stores/SKUs from DIS → SQL |
| `kpi-aggregate` | `15 0 * * *` | 02:15 winter / 02:15 summer | Snapshot yesterday's visits into `vp.KpiDaily` |
| `retention-sweep` | `30 1 * * 0` | 02:30 Sun winter / 03:30 Sun summer | GDPR retention purge |
| `dis-drift-check` | `0 * * * *` | Hourly | Compare local master data to DIS; emit drift events |
| `dlq-drain` | On-demand (alert-triggered) | — | Re-queue messages from notifications DLQ |

Each schedule and its Bicep wiring lives in `infra/modules/aca-job.bicep` (see COMP-008 TASK-002).

## Related documents

- [`jobs.md`](jobs.md) — per-job description, inputs, side effects, idempotency notes
- [`configuration.md`](configuration.md) — every environment variable the container reads
- [`observability.md`](observability.md) — metrics, traces, alert mappings
- [`../src/Vorespant.Jobs/Program.cs`](../src/Vorespant.Jobs/Program.cs) — dispatcher entry point
- [`../src/Vorespant.Jobs/JobRunner.cs`](../src/Vorespant.Jobs/JobRunner.cs) — timeout + metric wrapper
