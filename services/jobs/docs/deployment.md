# Deployment — Vorespant.Jobs

The jobs service ships as one container image (`vorespant-jobs:<tag>`) deployed as **five Azure Container Apps Jobs** per environment. Each job resource uses the same image but a different `JOB_NAME` env var and CRON expression; the in-image dispatcher routes by name.

## Bicep module

The generic job shape lives in [`infra/modules/aca-job.bicep`](../../../infra/modules/aca-job.bicep). It provisions `Microsoft.App/jobs@2024-03-01` with:

- User-assigned managed identity (same MI the notifications worker uses in the same env) with AcrPull, Key Vault Secrets User, AAD login in the SQL DB, and Service Bus Data Sender/Receiver on the notifications namespace
- Key Vault secret references for `sql-connection`, `appinsights-connection`, `sentry-dsn`, and optionally `servicebus-connection` when `needsServiceBus = true`
- Env vars: `JOB_NAME`, `AZURE_CLIENT_ID`, `DOTNET_ENVIRONMENT`, `SQL_CONNECTION`, `APPLICATIONINSIGHTS_CONNECTION_STRING`, `SENTRY_DSN`, `Telemetry__Service=vorespant-jobs`, optional `SERVICEBUS_CONNECTION`, optional `DIS_BASE_URL`, and optional `Jobs__Overrides__<jobName>__TimeoutSeconds`
- A trigger config — `Schedule` (CRON) or `Manual` — never both. `parallelism: 1, replicaCompletionCount: 1` on both shapes
- `replicaTimeout` capped at the ACA Consumption-plan hard limit (3600 s). The matching in-image timeout is resolved from `Jobs:Overrides:<jobName>:TimeoutSeconds` in `appsettings.json`, so the wall-clock ceiling and the dispatcher's `CancellationTokenSource` deadline stay in agreement.

## Per-environment wrappers

Each environment has its own `jobs.bicep` wrapper that invokes `aca-job.bicep` five times:

| File | Dev | Staging | Prod |
|------|-----|---------|------|
| Retry limit (scheduled) | 2 | 1 | 1 |
| Retry limit (manual dlq-drain) | 0 | 0 | 0 |
| DIS base URL required | No (stub default) | Recommended (sandbox) | Yes (real DIS) |

The five invocations per env:

| Job | Trigger | CRON (UTC) | Copenhagen winter | `needsServiceBus` | `disBaseUrl` |
|-----|---------|-----------|-------------------|-------------------|--------------|
| `master-data-sync` | Schedule | `0 0 * * *` | 02:00 daily | false | ✓ |
| `kpi-aggregate` | Schedule | `15 0 * * *` | 02:15 daily | false | — |
| `retention-sweep` | Schedule | `30 1 * * 0` | 02:30 Sun | false | — |
| `dis-drift-check` | Schedule | `0 * * * *` | top of every hour | true | ✓ |
| `dlq-drain` | Manual | — | on-call triggered | true | — |

## Wiring into the env main.bicep

Each env's `main.bicep` exposes four params that feed `jobs.bicep`:

```bicep
param deployJobs bool = false                    // feature flag
param jobsIdentityId string = ''                 // UAMI resource id
param jobsRegistryServer string = ''             // ACR login server
param jobsDisBaseUrl string = ''                 // empty = stub mode (jobs log [stub] + exit 0)
```

Turn `deployJobs` on only after:

1. COMP-005 has landed the ACA environment and created the jobs user-assigned managed identity
2. The identity has been added to `containerAppPrincipalIds` so the Key Vault role-assignment loop grants it Secrets User
3. `vorespant-jobs:<tag>` has been built and pushed to ACR (see [`../services/jobs/Dockerfile`](../Dockerfile))
4. For production only: `jobsDisBaseUrl` is set to the DIS adapter's internal FQDN (`https://vorespant-dis-adapter-prod-we.internal.<region>.azurecontainerapps.io`). A stub-mode run in prod would zero out `vp.Chain`, `vp.Store`, and `vp.Sku` and trigger the DriftDetected alarm.

## Pipeline integration

GitHub Actions `deploy.yml` deploys jobs as part of the env Bicep stack — no separate job-specific step. Because ACA's declarative update rewrites every Job resource, pushing a new `vorespant-jobs` image is equivalent to an atomic cutover: the next CRON tick pulls the new image, and in-flight runs keep using the old image until they exit.

### On-demand run of dlq-drain

The on-call runbook for the `ServiceBus.DLQ.DepthHigh` alert ends with:

```bash
az containerapp job start \
  --name vorespant-jobs-dlq-drain-prod-we \
  --resource-group rg-vorespant-prod
```

ACA schedules a one-off replica that runs to completion. Logs stream into App Insights under `cloud_RoleName == "vorespant-jobs"` with `Job == "dlq-drain"`.

## Verification

After a deploy, verify each job is registered:

```bash
az containerapp job list \
  --resource-group rg-vorespant-<env> \
  --query "[?starts_with(name, 'vorespant-jobs-')].{name:name, trigger:properties.configuration.triggerType, cron:properties.configuration.scheduleTriggerConfig.cronExpression}" \
  --output table
```

Expected output (for any env):

```
Name                                          Trigger    Cron
---------------------------------------------  ---------  -----------
vorespant-jobs-master-data-sync-<env>-we       Schedule   0 0 * * *
vorespant-jobs-kpi-aggregate-<env>-we          Schedule   15 0 * * *
vorespant-jobs-retention-sweep-<env>-we        Schedule   30 1 * * 0
vorespant-jobs-dis-drift-check-<env>-we        Schedule   0 * * * *
vorespant-jobs-dlq-drain-<env>-we              Manual
```

## Rollback

A bad `vorespant-jobs` image is rolled back by re-deploying Bicep with a previous `image_tag` — the same mechanism as every other ACA resource in the stack. See [`runbooks/rollback-deployment.md`](../../../requirements-workspace/architecture/operations/runbooks/rollback-deployment.md) for the exact commands.
