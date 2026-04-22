# Observability — retention & quotas

Every Log Analytics Workspace and App Insights component is provisioned by `infra/modules/monitoring.bicep`. This doc is the contract — what we pay for, how long data is kept, what happens when limits trip.

## Daily ingestion cap

| Env | Cap | Cap overage behaviour |
|-----|-----|-----------------------|
| dev     | 10 GB/day  | Ingestion stops until UTC midnight — alerts still fire from cached telemetry |
| staging | 25 GB/day  | Same |
| prod    | 100 GB/day | Same |

The cap exists to stop a runaway service (log storm, loop crash) from blowing the monthly budget. If the cap trips in prod:

1. An alert named `log-analytics-daily-cap-reached` fires to `ag-vorespant-{env}-p2`.
2. The on-call engineer identifies the noisy source via:
   ```kusto
   Usage
   | where TimeGenerated > ago(24h)
   | summarize GB = sum(Quantity) / 1000 by Solution, DataType
   | order by GB desc
   ```
3. If it's a legitimate spike (incident, rollout noise), temporarily raise the cap:
   ```bash
   az monitor log-analytics workspace update \
     --resource-group rg-vorespant-prod \
     --workspace-name log-vorespant-prod-we \
     --set workspaceCapping.dailyQuotaGb=150
   ```
   Revert at UTC midnight once the spike is over.
4. If it's a bug (e.g. a service logging every request at debug), roll back the offending revision:
   ```bash
   ./infra/scripts/rollback-container-app.sh --env prod --svc api
   ```

**Do not** raise the cap permanently without approval from the platform lead — the cap is a safety, not an obstacle.

## Retention

| Tier | Duration | Query cost | Query speed |
|------|----------|-----------|------------|
| Hot (interactive) | 90 days | Normal | Sub-second |
| Archive | 275 extra days (90 + 275 = 365 total) | ~1/5 the cost | Slower, requires `search` operator |
| Export (long-term) | Manual — not enabled yet | Blob storage rates | N/A |

Retention is set globally via the `AppTraces` table's `retentionInDays` / `totalRetentionInDays` (the module applies the default split to the workspace). If a specific table needs different retention (e.g. security-sensitive tables that must be kept longer), extend `monitoring.bicep` with additional `workspaces/tables` resources — do not hand-set retention in the portal.

## Query cost & performance

All queries go through the same LAW — there's no cross-workspace join cost. Keep interactive queries to 90 days; queries touching the archive tier cost noticeably more. The workbooks shipped with `infra/modules/workbooks.bicep` are pre-tuned to use the hot tier only.

## What to do when telemetry isn't flowing

1. Check the workspace is healthy:
   ```bash
   az monitor log-analytics workspace show --resource-group rg-vorespant-prod --workspace-name log-vorespant-prod-we --query "provisioningState"
   ```
2. Check the App Insights connection string is set on the container:
   ```bash
   az containerapp show --resource-group rg-vorespant-prod --name vorespant-api-prod-we \
     --query "properties.template.containers[0].env[?name=='APPLICATIONINSIGHTS_CONNECTION_STRING']"
   ```
3. Ensure the secret is current in Key Vault:
   ```bash
   az keyvault secret show --vault-name kv-vorespant-prod-we --name ApplicationInsights-ConnectionString --query "attributes.enabled"
   ```
4. Confirm the service sees it — `/health/ready` includes an App Insights check flag (added in COMP-016/TASK-003).

If all four pass and telemetry is still missing, check for an ingestion throttle on the workspace (`Operation` table, `OperationCategory == "IngestionThrottle"`).

## Cost guardrails

A monthly budget named `bgt-vorespant-{env}-observability-monthly` (configured per env) alerts at 80 % actual and 100 % forecast. Thresholds land in `bgt-vorespant-shared-acr-monthly` for the platform group — the observability budget adds a service-specific view.
