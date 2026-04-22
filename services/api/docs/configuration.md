# Configuration

All configuration is loaded from environment variables + `appsettings.{Environment}.json` at startup. The application refuses to start if a required variable is missing.

In Azure the secret values resolve via Key Vault references on the Container App (`SQL_CONNECTION`, `REDIS_CONNECTION`, etc.). Locally (`docker compose up`), missing values simply disable the corresponding feature — the SQL / Redis / Service Bus health checks skip themselves and the worker components log-and-drop instead of publishing messages.

| Variable | Type | Required (prod) | Default | Description |
|----------|------|-----------------|---------|-------------|
| `ASPNETCORE_ENVIRONMENT` | enum (`Development`, `Staging`, `Production`) | Yes | `Development` | Standard ASP.NET Core environment name. |
| `SQL_CONNECTION` | string (connection string) | Yes | — | Azure SQL connection. Must use the managed-identity auth (no password). Skipped locally. |
| `REDIS_CONNECTION` | string (connection string) | Yes | — | Azure Cache for Redis connection. |
| `SERVICEBUS_FQNS` | string (FQDN) | Yes | — | Service Bus namespace fully-qualified DNS name (e.g. `sb-vorespant-prod-we.servicebus.windows.net`). |
| `SERVICEBUS_OUTBOX_QUEUE` | string | Yes | — | Name of the outbox queue for the health check. |
| `SENTRY_DSN` | string (URL) | No | — | Sentry DSN for error reporting. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | string | Yes | — | Application Insights connection string. |
| `JWT_SIGNING_KEY` | string | Yes | — | Currently unused by the API (JWKS-based validation) — present for any future HS256 signing. |
| `GIT_SHA` | string | No | `local` | Short git SHA for version reporting (`/health`). Injected by CI at build time. |
| `Auth__ExternalTenant__Authority` | string (URL) | Yes | — | Issuer URL for Entra External ID tokens. |
| `Auth__ExternalTenant__Audience` | string | Yes | `api://vorespant-api` | Audience for Entra External ID tokens. |
| `Auth__WorkforceTenant__Authority` | string (URL) | Yes | — | Issuer URL for DRS workforce tokens. |
| `Auth__WorkforceTenant__Audience` | string | Yes | `api://vorespant-api` | Audience for DRS workforce tokens. |
| `Logging__LogLevel__Default` | enum | No | `Information` | Serilog minimum level. |
| `Telemetry__Service` | string | Yes | `api` | Value emitted on every telemetry record — used by App Insights dashboards. |

## Bicep parameters

`infra/environments/{env}/api.bicep` accepts the runtime parameters: `imageTag`, `containerAppsEnvironmentId`, `apiIdentityId`, `registryServer`, `keyVaultUri`. The Key Vault secrets named `Sql-ConnectionString`, `Redis-Connection`, `ServiceBus-Connection`, `Sentry-Dsn`, `ApplicationInsights-ConnectionString`, `Jwt-SigningKey` must exist and the API's user-assigned identity must have `Key Vault Secrets User` on the vault.
