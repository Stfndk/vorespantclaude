# Alert Catalog — Vores Pant

Every alert that can page an engineer. Kept in lock-step with `infra/modules/alerts.bicep`. If you add or change an alert there, update this doc in the same PR.

## Severity model

| Severity | Meaning | Who it wakes up | Response SLA |
|----------|---------|-----------------|--------------|
| **P1** | Production customer impact or imminent outage | PagerDuty → on-call rotation + Teams + email | 15 min acknowledge, 1 h mitigate |
| **P2** | Degraded experience, SLO at risk, near-term human action required | Teams + email (no page) | 1 h triage, 4 h mitigate |
| **P3** | Informational / nice-to-have | Teams only, `#vorespant-platform-noise` | Best-effort |

Only **P1** pages — everything else is Teams + email to avoid alert fatigue. When in doubt, downgrade rather than page.

## Routing

| Channel | Target | Purpose |
|---------|--------|---------|
| PagerDuty | Events API v2 routing key stored in `kv-vorespant-{env}-we / PagerDuty-RoutingKey-Platform` | Pages the platform on-call for P1 |
| Teams | Incoming webhook stored in `kv-vorespant-{env}-we / Teams-Webhook-Alerts` | Posts into `#vorespant-alerts` |
| Email | `platform@dansk-retursystem.dk` distribution list | Async audit trail |

Both action groups use the Azure Monitor **common alert schema**. If you need to customise the PagerDuty or Teams payload, add a Logic App receiver rather than changing the schema.

## The alerts

### P1 — 5xx spike (API)
- **Condition:** >50 failed requests over 5 min (= >10/min) on `requests/failed` metric
- **Scope:** App Insights component for this env
- **Evaluation:** every 1m, window 5m
- **Runbook:** `requirements-workspace/architecture/operations/runbooks/rollback-deployment.md` — most 5xx spikes correlate with a bad release
- **Tuning tips:** if legitimate traffic spikes push 5xx counts transiently above threshold, raise the threshold proportionally rather than the window — longer windows delay response.

### P1 — Container App restart count (per service)
- **Condition:** `RestartCount` > 2 in 10m on any Container App id passed to the module
- **Scope:** Each `Microsoft.App/containerApps` resource
- **Evaluation:** every 1m, window 10m
- **Runbook:** `requirements-workspace/architecture/operations/runbooks/rollback-deployment.md`
- **Tuning tips:** ACA restarts legitimately on scale events and during zero-downtime deploys, but those complete in seconds — a true crash loop shows consecutive restart events. If a rollout triggers false positives, gate the alert on deployment-in-progress via a maintenance-window tag.

### P1 — Availability test failure (staging, prod)
- **Condition:** `/health/ready` returns non-200 from ≥2 of 3 regions (West EU, North EU, UK South)
- **Scope:** App Insights webTest + component
- **Evaluation:** every 1m, window 5m
- **Runbook:** `requirements-workspace/architecture/operations/runbooks/incident-response.md` (create if missing)
- **Tuning tips:** single-region failures are often ISP incidents — the 2-of-3 threshold exists to filter those out. If one region shows persistent false positives, raise it with MS Support before tuning.

### P1 — DIS circuit breaker open >5m
- **Condition:** Custom metric `dis.circuit.state` with dimension `state="open"` held for 5 consecutive minutes
- **Scope:** Log Analytics (Kusto over `AppMetrics`)
- **Evaluation:** every 1m, window 5m
- **Runbook:** `docs/integrations/dis.md` — DIS adapter operational runbook (add in COMP-007)
- **Tuning tips:** the adapter emits `state` transitions; an open state >5m means all retries exhausted and downstream calls are failing fast. If the open state is intentional (DIS maintenance window), silence via Azure Monitor action group suppression, not by changing the threshold.

### P2 — Error rate > 1% (API, 5m)
- **Condition:** `failed / total > 0.01` with `total > 100` (guards against low-volume false positives)
- **Scope:** LAW (Kusto over `AppRequests`)
- **Evaluation:** every 5m, window 5m
- **Runbook:** Triage via the "Vores Pant — Ops" workbook → Top exception types panel
- **Tuning tips:** the `total > 100` floor is deliberately low for dev/staging. Raise it for prod once real traffic patterns stabilise.

### P2 — p95 latency > 500ms (API, 10m)
- **Condition:** `percentile(DurationMs, 95) > 500` by OperationName
- **Scope:** LAW (Kusto over `AppRequests`)
- **Evaluation:** every 5m, window 10m
- **Runbook:** Check the Ops workbook latency panel; correlate with DB / Redis dependency latency
- **Tuning tips:** the latency SLO is <500ms p95. This alert is the early warning — it fires well before the SLO burn-rate alert (future).

### P2 — API avg duration > 800ms (coarse metric)
- **Condition:** `requests/duration` average > 800ms
- **Scope:** App Insights metric
- **Evaluation:** every 1m, window 10m
- **Runbook:** same as p95 alert above
- **Tuning tips:** this is the fast-path coarse metric. If it fires alone without the p95 log alert, it's probably a long-tail outlier — check the workbook for a handful of slow operations before paging.

### P2 — DB CPU > 80% (15m)
- **Condition:** `cpu_percent` > 80 average over 15m
- **Scope:** SQL server or PostgreSQL Flexible Server (deploys only when `sqlServerId` passed to module)
- **Evaluation:** every 5m, window 15m
- **Runbook:** `requirements-workspace/architecture/operations/runbooks/scale-manually.md`
- **Tuning tips:** unplanned spikes typically trace to a runaway query — start with Azure Monitor's "query performance insight" before scaling up.

### P2 — Service Bus DLQ depth > 0
- **Condition:** `DeadletteredMessages` maximum > 0 over 15m
- **Scope:** Service Bus namespace (deploys only when `serviceBusNamespaceId` passed)
- **Evaluation:** every 5m, window 15m
- **Runbook:** `docs/integrations/service-bus.md` (create in COMP-012)
- **Tuning tips:** `autoMitigate: false` — we want the alert to stay lit until someone drains the DLQ. Silent auto-mitigation would hide ongoing consumer failures.

### P2 — Log Analytics daily cap reached
- **Condition:** `Operation` table shows a "Data Collection Stopped" event
- **Scope:** LAW (Kusto over `Operation`)
- **Evaluation:** every 10m, window 10m
- **Runbook:** [quotas.md § Daily ingestion cap](quotas.md#daily-ingestion-cap)

## Onboarding — lighting up alerts for a new environment

The chicken-and-egg: alerts reference two Key Vault secrets, but the KV must exist before the secrets can be seeded. Flow:

1. First `az deployment sub create` with `deployAlerts=false` (default) — creates RG, monitoring, KV, RBAC, workbooks.
2. `./infra/scripts/seed-keyvault.sh --env <env> --apply` — writes placeholder values for `Teams-Webhook-Alerts` and `PagerDuty-RoutingKey-Platform`.
3. Replace the placeholders with real values:
   ```bash
   az keyvault secret set --vault-name kv-vorespant-<env>-we \
     --name Teams-Webhook-Alerts --value '<teams-webhook-url>'
   az keyvault secret set --vault-name kv-vorespant-<env>-we \
     --name PagerDuty-RoutingKey-Platform --value '<pd-routing-key>'
   ```
4. Redeploy with `deployAlerts=true` to provision alerts + availability test.

## Pager test (required before going live in prod)

After the first prod deploy with `deployAlerts=true`, run a pager test end-to-end:

1. In the Azure Portal, open alert `alert-vorespant-prod-5xx-spike` and click **Test action group**.
2. Confirm:
   - ✅ PagerDuty incident raised, on-call engineer acknowledged within 15 min
   - ✅ Teams post in `#vorespant-alerts`
   - ✅ Email received by `platform@dansk-retursystem.dk`
3. Record the test in `requirements-workspace/architecture/operations/test-log.md`.

Repeat quarterly, and every time the PagerDuty routing key rotates.

## Adding a new alert

1. Add the rule to `infra/modules/alerts.bicep` with severity 1 (P1) or 2 (P2).
2. Append a section to this doc with the same structure as the others above.
3. Link to a runbook — alerts without runbooks get rejected in PR review. If the runbook doesn't exist yet, create a stub under `architecture/operations/runbooks/`.
4. PR must include the `alerts` label so the observability owner auto-reviews.
