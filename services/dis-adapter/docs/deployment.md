# DIS Adapter — Deployment

The DIS adapter deploys as an Azure Container App via the per-environment Bicep files under `infra/environments/{env}/dis-adapter.bicep`, all of which consume the dedicated shared module `infra/modules/dis-adapter.bicep`.

## Why a dedicated module (not the generic `container-app.bicep`)

The generic Container App module hard-wires six Key Vault secrets (SQL, Redis, Service Bus, JWT, Sentry, App Insights). The DIS adapter uses **none** of Redis / Service Bus / JWT — it is a stateless, read-only facade over the four upstream DIS systems and only needs SQL (for the audit log), App Insights, Sentry, and an optional OAuth2 client secret. Carrying the other secrets anyway would confuse the service's own "is this channel configured?" checks and leak implicit surface area.

A dedicated module also lets the DIS adapter follow the optional-secret pattern (from `container-app-worker.bicep`) for `Dis-ClientSecret-Primary` — blank secret name = stub mode, which matches how the service validates config at startup.

## Sizing

| Environment | Min / Max replicas | CPU / Memory | Scale rule |
|-------------|-------------------|--------------|------------|
| dev | 1 / 2 | 0.5 vCPU / 1 Gi | 30 concurrent HTTP requests |
| staging | 1 / 4 | 0.5 vCPU / 1 Gi | 30 concurrent HTTP requests |
| prod | 2 / 8 | 0.5 vCPU / 1 Gi | 30 concurrent HTTP requests |

Why lower than the API (max 20, 50 concurrent):

- Each DIS request is a downstream HTTP round-trip with Polly retries on top, so the per-replica latency budget is tighter. A concurrency target of 30 keeps the replica warm enough that Polly's circuit breaker can see real traffic and keeps p95 predictable.
- DIS is the slowest upstream we have. Scaling **wide** rather than tall protects against a single wedged replica starving the rest of the fleet — a stuck Polly timeout in one replica can't back up the other seven.
- The adapter is stateless; no per-replica warm-up cost beyond the OAuth2 token cache (which each replica fills in < 1s on first use).

Production min 2 gives single-replica-loss tolerance: one restart doesn't interrupt DIS-backed flows (alarm acknowledgement, master-data sync, RVM reset tickets).

## Ingress

**Internal only.** The DIS adapter is never called from the internet — only the API calls it, and it does so over ACA-internal DNS (`vorespant-dis-adapter-{env}-we.internal.<env>.azurecontainerapps.io`). APIM does not route to the adapter.

The internal FQDN is exposed as a module output (`containerAppInternalFqdn`) and will be fed into the API's `Dis:BaseUrl` configuration once the DIS adapter moves to a direct-call architecture. Today the API talks to the adapter via the shared ACA environment's service discovery.

## Identity

User-assigned managed identity (`vorespant-dis-adapter-{env}-mi`) owns:

- `AcrPull` on the ACR (`crvorespantshared`) — pull the image at container start
- `Key Vault Secrets User` on the per-environment KV — resolve the four secret refs below
- Managed-identity database login on the Azure SQL server (granted via a DbUp migration, not in Bicep) — insert rows into `vp.DisAuditLog`

The MI must be present in the subscription-scoped `containerAppPrincipalIds` array so the `kvRbacApps` loop in `main.bicep` grants it Secrets User at deploy time. Otherwise the container fails to start with a 403 on the secret ref.

## Secrets

Referenced from Key Vault at container start. The module pulls these from each env's KV:

| Secret name | Purpose | Required? |
|-------------|---------|-----------|
| `Sql-ConnectionString` | DIS audit log writes (`vp.DisAuditLog`) | Required |
| `Sentry-Dsn` | Unhandled-exception tracking | Required |
| `ApplicationInsights-ConnectionString` | Distributed traces + custom metrics (`DisMetrics`) | Required |
| `Dis-ClientSecret-Primary` | OAuth2 client-credentials flow secret | Optional (empty = stub mode) |

All four are already in the `seed-keyvault.sh` catalogue so they exist as placeholders in every env. Real values for `Dis-ClientSecret-Primary` are manual handoffs from DRS ops per `docs/security/secrets-inventory.md`.

If a required secret is missing and the ref is declared, the Container App fails to start — this is deliberate. Fix the missing secret before retrying deployment.

## Stub mode vs live mode

The module exposes six `Dis:*` parameters. If **any** of `disBaseUrl`, `disTokenUrl`, `disClientId`, or `disClientSecretName` is blank, the module omits the `Dis__*` env vars **and** the `Dis-ClientSecret` ref from the container. The service's configuration validator reads this as stub mode and registers the in-memory facade stack instead of the real HTTP client + Polly pipeline + OAuth2 token provider.

| Environment | Default posture | Why |
|-------------|----------------|-----|
| dev | Stub | No DIS sandbox account has been handed over yet. Endpoints return canned DTOs. |
| staging | Live (DIS sandbox) | UAT traffic exercises the real HTTP + Polly + OAuth stack against the sandbox facade. |
| prod | Live (DIS production) | Live retail integration. |

The module output `inStubMode` is a boolean that rolls up to `main.bicep`'s `disAdapterInStubMode` output — handy for smoke-test scripts that want to assert "yes, staging is actually hitting the sandbox".

## Revision strategy

Single-revision mode. Rollbacks via image swap:

```bash
az containerapp update \
  --name vorespant-dis-adapter-prod-we \
  --resource-group rg-vorespant-prod \
  --image crvorespantshared.azurecr.io/dis-adapter:<previous-sha>
```

Target rollback window per operations standard: 5 minutes. Because the adapter is stateless (the OAuth2 token cache is per-replica and rebuilt in < 1s), a full rolling restart across 8 replicas completes well inside the readiness-probe window.

## Deployment feature flag

Each env's `main.bicep` gates the module behind `deployDisAdapter` (default `false`). Flip it to `true` once:

1. `COMP-005` has provisioned the shared ACA environment — `containerAppsEnvironmentId` is known
2. The `vorespant-dis-adapter-{env}-mi` user-assigned MI exists and is in `containerAppPrincipalIds`
3. The `dis-adapter` image has been pushed to ACR (first pipeline run builds the image)
4. `Dis-ClientSecret-Primary` has been seeded in the env's Key Vault (required for staging/prod live mode; any placeholder works for dev stub mode)

This matches the pattern used for `deployEdge`, `deployNotificationsWorker`, `deployAlerts` — progressive rollout without breaking dependent modules.
