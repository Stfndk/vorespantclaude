# Database — Vores Pant

Azure SQL Database is our single system-of-record. All business entities live
here; caches (Redis, COMP-010) are reconstructable from this data. Per
[ADR-003](../adr/ADR-003-azure-sql-over-postgresql.md) we picked Azure SQL over
PostgreSQL because the DRS Bilag 5 stack is Dapper + SqlClient oriented and DBA
review is simpler on explicit T-SQL migrations.

## Topology

One logical server + one database per environment.

| Env | Logical server | Database | SKU | Zone-redundant | Backup redundancy |
|-----|----------------|----------|-----|----------------|-------------------|
| dev | `sql-vorespant-dev-we` | `vorespant` | GP_S_Gen5_2 (serverless) | No | Local |
| staging | `sql-vorespant-staging-we` | `vorespant` | GP_S_Gen5_2 (serverless) | No | Geo |
| prod | `sql-vorespant-prod-we` | `vorespant` | GP_Gen5_4 | Yes | Geo |

The serverless SKUs in dev/staging auto-pause after 60 minutes of idleness and
resume on first connection (~60s cold start). That is acceptable for non-prod
workloads and trims roughly 60% of non-business-hours compute cost. Production
stays provisioned — no auto-pause — to keep request latency predictable.

## Authentication

**Entra-ID only.** The server is configured with `azureADOnlyAuthentication = true`
so SQL-logins are rejected regardless of whether they ever existed. The AD admin
is an Entra group, not an individual — `drs-vorespant-{env}-sql-admin` —
membership is managed in Entra, not in T-SQL.

Every workload that reaches the database does so with its Container App
Managed Identity:

* `id-vorespant-api-{env}` — `db_datareader` + `db_datawriter` + EXECUTE on a
  named set of stored procedures
* `id-vorespant-jobs-{env}` — `db_datareader` + `db_datawriter` on the full
  schema (retention sweeps, KPI aggregates)
* `id-vorespant-notifications-worker-{env}` — `db_datareader` +
  `db_datawriter` on the `notifications` tables only
* `id-vorespant-dis-adapter-{env}` — `db_datareader` on `stores` +
  `db_datawriter` on `rvm_service_cases`

The grant statements live in the V1 migration scripts under
`db/migrations/Scripts/` and are re-applied idempotently on every DbUp run.

## Network exposure

`publicNetworkAccess = Disabled` on the server, full stop. The only way into
the database is a private endpoint on the environment's VNet:
`pe-sql-vorespant-{env}-we` → subnet `snet-data` → private DNS zone
`privatelink.database.windows.net`.

Until COMP-005 (aca-environment) lands the VNet, the private endpoint is not
wired — the server is effectively unreachable. That is intentional. Migrations
can only run via the ACA Job `vorespant-migrate-{env}-we` once the VNet +
Container Apps environment are in place.

## Encryption

* **In transit:** TLS 1.2 minimum (`minimalTlsVersion = '1.2'`). Client
  connections must set `Encrypt=Strict` and `TrustServerCertificate=false` — enforced
  in `services/shared/Vorespant.Data/ISqlConnectionFactory`.
* **At rest:** Transparent Data Encryption (TDE) with a service-managed key.
  Bring-your-own-key via Key Vault is a Tier-1 uplift considered in M4.

## Backups

* **Short-term (point-in-time restore):** 35-day PITR (the maximum for Gen5
  General Purpose) with 24-hour differentials.
* **Long-term retention:** weekly full backup kept for 52 weeks (rolling
  one-year archive). No monthly/yearly LTR tier — the weekly cadence is enough
  for DRS's audit obligations.
* **Backup redundancy:** `Geo` in staging + prod (paired region: North Europe).
  `Local` in dev — we do not need cross-region restores for developer scratch
  data and the storage cost savings are material.

Restore drill: the **Restore database** runbook under
`architecture/operations/runbooks/restore-database.md` uses the PITR window.
Once a year (see M4 hardening) we test a cross-region restore from the
geo-redundant backup into a scratch RG.

## Observability

**Server-level diagnostic settings** stream the following to the environment
Log Analytics Workspace (`log-vorespant-{env}-we`):

* `DevOpsOperationsAudit` — admin + schema changes

**Database-level diagnostic settings** stream to the same workspace:

* `SQLSecurityAuditEvents` — BATCH_COMPLETED_GROUP +
  SUCCESSFUL/FAILED_DATABASE_AUTHENTICATION_GROUP (90-day retention)
* `Errors`, `Timeouts`, `Blocks`, `Deadlocks`
* `DatabaseWaitStatistics`
* `QueryStoreRuntimeStatistics`, `QueryStoreWaitStatistics`
* `AutomaticTuning`
* Metrics — Basic + InstanceAndAppAdvanced + WorkloadManagement

Threat Protection (formerly ATP) is `Enabled` — suspicious-activity alerts are
emailed to `platform@dansk-retursystem.dk` and surface in the P2 action group.

The alerts module (`infra/modules/alerts.bicep`) already has a **DB CPU > 80%
for 15m** metric alert wired to the database id — it goes live the moment the
workspace is linked.

## Migrations — DbUp (COMP-009 TASK-002)

Migrations ship as a standalone console app built from `db/migrations/` and
packaged as `crvorespantshared.azurecr.io/vorespant-migrate:{git-sha}`. Each
deploy runs the migration image as an ACA Job
(`vorespant-migrate-{env}-we`) **before** rolling the API forward.

Script naming: `Scripts/Vxxxx__description.sql`. DbUp records executed scripts
in `SchemaVersions` — re-running the job is idempotent.

See `db/migrations/README.md` (arrives with TASK-002) for the full migration
author workflow and the V1 schema.

## Data access — Dapper (COMP-009 TASK-003)

Application code talks to the database through
`services/shared/Vorespant.Data`. Repositories per aggregate root (Stores,
Visits, Users …) with Dapper + Dapper.Contrib. Every connection is minted by
`ISqlConnectionFactory` which enforces `Encrypt=Strict` and token-based AAD
auth with the Managed Identity. Transient errors are retried with Polly on the
SQL-specific error codes (40501, 40613, 49918, …) on read-only or
demonstrably-idempotent writes.

No raw SQL strings in service code — all T-SQL lives in the repository layer
so DBAs can review it independently of business logic.

## Open items to resolve when subsequent components land

* **Private endpoint wire-up** — add `subnetId` + `privateDnsZoneId` to every
  `sql.bicep` instantiation in `environments/*/main.bicep` (M1 COMP-005).
* **Vulnerability-assessment storage** — `storageContainerPath` is currently
  empty; set it to the audit container in `sa-vorespant-{env}` once COMP-011
  (Blob) lands.
* **Managed-identity grants** — COMP-005 creates the per-service MIs; the V1
  migration appends their DB role memberships inside a `MERGE` block.

## Runbooks

* [Restore database](../../architecture/operations/runbooks/restore-database.md) — PITR + LTR steps
* [Rotate secrets](../../architecture/operations/runbooks/rotate-secrets.md) — AAD admin group rotation
* [Rollback deployment](../../architecture/operations/runbooks/rollback-deployment.md) — interaction with migrations
