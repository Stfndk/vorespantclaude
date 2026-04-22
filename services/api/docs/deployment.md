# Deployment

The API deploys as an Azure Container App via the per-environment Bicep files under `infra/environments/{env}/api.bicep`, all of which consume the shared module `infra/modules/container-app.bicep`.

## Sizing

| Environment | Min / Max replicas | CPU / Memory | Scale rule |
|-------------|-------------------|--------------|------------|
| dev | 1 / 3 | 0.5 vCPU / 1 Gi | 50 concurrent HTTP requests |
| staging | 2 / 10 | 1.0 vCPU / 2 Gi | 50 concurrent HTTP requests |
| prod | 2 / 20 | 1.0 vCPU / 2 Gi | 50 concurrent HTTP requests |

Prod matches the operations standard target — p95 < 300 ms at 150 rps sustained.

## Ingress

Internal only — APIM is the sole caller. The internal FQDN is output from the module (`containerAppInternalFqdn`) and fed into APIM's backend configuration by `infra/environments/{env}/apim.bicep` (COMP-004/TASK-001).

## Identity

User-assigned managed identity (`vorespant-api-{env}-mi`) owns:

- `AcrPull` on the ACR (`crvorespantshared`)
- `Key Vault Secrets User` on the per-environment KV
- `Azure Service Bus Data Sender` on the outbox queue + visit/rvm topics
- `Azure Service Bus Data Receiver` on subscriptions read by the API
- Managed-identity database login on the Azure SQL server (granted via a DbUp migration, not in Bicep)

## Secrets

Referenced from Key Vault at container start. The following secrets must exist in each environment's KV:

- `Sql-ConnectionString`
- `Redis-Connection`
- `ServiceBus-Connection`
- `Sentry-Dsn`
- `ApplicationInsights-ConnectionString`
- `Jwt-SigningKey`

If any secret is missing and the ref is declared in the module, the Container App fails to start — this is deliberate. Fix the missing secret before retrying deployment.

## Revision strategy

Single-revision mode. Rollbacks via image swap:

```bash
az containerapp update \
  --name vorespant-api-prod-we \
  --resource-group rg-vorespant-prod \
  --image crvorespantshared.azurecr.io/api:<previous-sha>
```

Target rollback window per operations standard: 5 minutes.
