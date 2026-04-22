# Infra Modules

Reusable Bicep modules. Populated during M1 by COMP-003..017 tasks in `implementation/tasks/`.

| Module | Purpose | Component | Status |
|--------|---------|-----------|--------|
| `acr.bicep` | Premium ACR with geo-replication, trust, soft-delete | COMP-017 | ✅ done |
| `keyvault.bicep` | Entra-RBAC KV, purge protection, soft-delete, diag settings | COMP-015 | ✅ done |
| `container-app.bicep` | Parameterised Container App with MI + KV refs + probes | COMP-005 | ✅ done (TASK-004) |
| `role-assignment.bicep` | Deterministic RBAC grant (AcrPull, AcrPush, KV roles, ...) | shared | ✅ done |
| `management-lock.bicep` | RG-scope CanNotDelete/ReadOnly lock helper | shared | ✅ done |
| `budget.bicep` | Subscription-scope Consumption Budget with two thresholds | shared | ✅ done |
| `private-endpoint.bicep` | PE + Private-DNS-zone wiring (KV, ACR, SQL, etc.) | shared | ✅ done |
| `monitoring.bicep` | Log Analytics workspace + workspace-based App Insights + LA Solutions | COMP-016 | ✅ done (TASK-001) |
| `alerts.bicep` | Action Groups (P1 + P2) + metric + log alerts + availability test | COMP-016 | ✅ done (TASK-002) |
| `workbooks.bicep` | Shared workbooks: Ops + Per-Service drill-down | COMP-016 | ✅ done (TASK-002) |
| `sql.bicep` | Azure SQL (or PostgreSQL Flexible) + firewall + MI auth | COMP-009 | ⏳ pending |
| `redis.bicep` | Azure Cache for Redis | COMP-010 | ⏳ pending |
| `storage.bicep` | Blob storage for receipts, exports | COMP-011 | ⏳ pending |
| `servicebus.bicep` | Service Bus namespace, queues, topics | COMP-012 | ⏳ pending |
| `aca-environment.bicep` | Container Apps environment (VNet, Log Analytics) | COMP-005 | ⏳ pending |
| `aca-job.bicep` | ACA Job for migrations / scheduled tasks | COMP-008 | ⏳ pending |
| `apim.bicep` | APIM Developer tier instance | COMP-004 | ⏳ pending |
| `frontdoor.bicep` | Azure Front Door Premium + WAF | COMP-003 | ⏳ pending |

## Environment composition

Environment entry points live under `infra/environments/<env>/main.bicep`:

- `environments/shared/main.bicep` — ACR + shared DNS zones + cross-env RBAC
- `environments/dev/main.bicep` — RG + Key Vault + RBAC + (future) rest of the stack
- `environments/staging/main.bicep` — as dev
- `environments/prod/main.bicep` — as staging + `prod-locks.bicep` on the KV

## Conventions

- **Tags** on every resource: `Product`, `Environment` (or `Scope: Shared`), `Owner`, `CostCenter`.
- **Naming**: `cr<product><suffix>` (ACR, global unique), `kv-<product>-<env>-we`, `<product>-<service>-<env>-we`.
- **Entra only**: every auth grant uses RBAC — no connection strings, no access policies.
- **Locks**: production resources that would cascade if deleted get `CanNotDelete` locks.
- **Budgets**: any resource that could run away cost-wise has a `bgt-<product>-<resource>-monthly` budget.
