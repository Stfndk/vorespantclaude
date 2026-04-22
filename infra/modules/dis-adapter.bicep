// ============================================================================
//  Vores Pant — DIS Adapter Container App module  (COMP-007 / TASK-003)
// ----------------------------------------------------------------------------
//  Deploys vorespant-dis-adapter-{env}-we into the shared ACA environment.
//  The DIS adapter is internal-only: only the API calls it (service-to-service
//  over ACA DNS), never external traffic. It owns the Polly pipelines, OAuth
//  token cache and circuit-state metrics for the four upstream DIS facades
//  (Navision, Tomra, Zylinc, CRM) implemented in COMP-007 TASK-002.
//
//  Why its own module rather than reusing container-app.bicep:
//    * container-app.bicep hard-wires six Key Vault secrets (SQL, Redis,
//      Service Bus, JWT, Sentry, AppInsights) — the DIS adapter uses none of
//      Redis / Service Bus / JWT. Carrying those env vars anyway would confuse
//      the service's own "is config present?" checks and leak an implicit
//      surface area.
//    * The Dis-ClientSecret is optional (empty secret name = stub mode), so
//      the module needs the `empty(…) ? [] : […]` branching pattern used by
//      container-app-worker.bicep — not the fixed secret array of the main
//      module.
//
//  Defaults match the operations standard and the COMP-007 TASK-003 spec:
//    * single revision mode
//    * internal ingress only (targetPort 8080)
//    * http-concurrent 30 scale rule (lower than the API: DIS calls are more
//      expensive per-request so we want headroom in the replica count)
//    * probes against /health/live + /health/ready
//    * SQL (required) + App Insights + Sentry + Dis-ClientSecret (optional)
//
//  Consumers:
//    * environments/dev/dis-adapter.bicep
//    * environments/staging/dis-adapter.bicep
//    * environments/prod/dis-adapter.bicep
// ============================================================================

@description('Azure region (must match the ACA environment region)')
param location string

@description('Product short-name — used in resource naming (e.g. "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Existing Container Apps environment resource id')
param containerAppsEnvironmentId string

@description('Full ACR image reference, e.g. crvorespantshared.azurecr.io/dis-adapter:{tag}')
param image string

@description('Resource id of the user-assigned managed identity the app runs under')
param userAssignedIdentityId string

@description('ACR pull identity — typically the same as userAssignedIdentityId')
param registryIdentityId string

@description('ACR login server (e.g. crvorespantshared.azurecr.io)')
param registryServer string

@description('Key Vault resource uri prefix for secret references, e.g. https://kv-vorespant-prod-we.vault.azure.net')
param keyVaultUri string

@description('Exposed HTTP port inside the container')
param targetPort int = 8080

@description('Min replica count. Staging/prod keep ≥1 so the token cache stays warm and the first request never pays a cold-start tax.')
@minValue(0)
param minReplicas int = 1

@description('Max replica count. DIS is the slowest upstream we have, so headroom above the API (max 20) is intentional — one wedged replica should not starve the fleet.')
@minValue(1)
param maxReplicas int = 8

@description('HTTP concurrent requests per replica (scale trigger). Lower than the API (50) because every DIS request is a downstream HTTP round-trip plus Polly retries, so per-replica latency budgets are tighter.')
param scaleConcurrentRequests int = 30

@description('CPU cores per replica')
param cpu string = '0.5'

@description('Memory per replica (Gi)')
param memory string = '1Gi'

// ----------------------------------------------------------------------------
//  DIS-specific configuration surface — every value below maps 1:1 to the
//  `Dis:*` keys read by Vorespant.Dis.Api.DependencyInjection. Leave them empty
//  to keep the service in stub mode; the service's configuration validator
//  will short-circuit real-HTTP stack registration when any required key is
//  blank.
// ----------------------------------------------------------------------------

@description('Base URL of the upstream DIS facade. Empty = service runs in stub mode (in-memory DTOs, no HTTP out). Typical value: https://dis.dansk-retursystem.dk')
param disBaseUrl string = ''

@description('OAuth2 token endpoint for client-credentials flow. Empty = stub mode.')
param disTokenUrl string = ''

@description('OAuth2 client id registered for the DIS adapter. Not secret (audited in access logs).')
param disClientId string = ''

@description('OAuth2 scope requested in the token request. Defaults to the DIS facade app-id URI used in dev/staging.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name holding the DIS OAuth2 client secret. Empty = stub mode (no token fetch).')
param disClientSecretName string = ''

@description('Refresh skew in seconds — the token provider refreshes this many seconds before expiry so a long-running request never races the expiry boundary. 60s matches the COMP-007 TASK-002 contract tested in DisOAuthTokenProviderTests.')
param disRefreshSkewSeconds int = 60

@description('Additional environment variables to surface to the container (e.g. GIT_SHA)')
param extraEnvVars array = []

@description('Tag block applied to the Container App resource')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
  Component: 'COMP-007'
  Role: 'dis-adapter'
}

// ----------------------------------------------------------------------------
//  Derived values
// ----------------------------------------------------------------------------

var resourceName = '${product}-dis-adapter-${environmentName}-we'

// Surface the MI's client-id so DefaultAzureCredential inside the container
// picks the correct identity (there's only one attached today, but being
// explicit is cheap insurance and mirrors the container-app-worker pattern).
var miClientIdLookup = reference(userAssignedIdentityId, '2023-01-31').clientId

// Stub-mode gate — if any of the three required DIS settings are blank we
// leave the `Dis__*` envs plus the client-secret reference off the container,
// which is exactly what the service expects to trigger stub-mode registration.
// (The bicep boolean is reflected in the env vars below via `empty()`.)
var inStubMode = empty(disBaseUrl) || empty(disTokenUrl) || empty(disClientId) || empty(disClientSecretName)

// ----------------------------------------------------------------------------
//  Key Vault secret references
//  Required: SQL (audit log persistence), App Insights, Sentry.
//  Optional: Dis-ClientSecret — only attached when a secret name was supplied
//  and stub mode is off.
// ----------------------------------------------------------------------------

var kvSecretNames = {
  sql: 'Sql-ConnectionString'
  sentry: 'Sentry-Dsn'
  appInsights: 'ApplicationInsights-ConnectionString'
}

var requiredSecrets = [
  {
    name: 'sql-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.sql}'
    identity: userAssignedIdentityId
  }
  {
    name: 'sentry-dsn'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.sentry}'
    identity: userAssignedIdentityId
  }
  {
    name: 'appinsights-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.appInsights}'
    identity: userAssignedIdentityId
  }
]

var disClientSecretRef = inStubMode ? [] : [
  {
    name: 'dis-client-secret'
    keyVaultUrl: '${keyVaultUri}/secrets/${disClientSecretName}'
    identity: userAssignedIdentityId
  }
]

var secrets = concat(requiredSecrets, disClientSecretRef)

// ----------------------------------------------------------------------------
//  Environment variables — baseline is always present. DIS-specific envs are
//  only appended when stub mode is off. The service's configuration validator
//  treats a blank Dis:BaseUrl as "stub"; we mirror that by omitting the envs
//  entirely, which makes the container logs unambiguous at startup.
// ----------------------------------------------------------------------------

var baseEnv = [
  { name: 'ASPNETCORE_ENVIRONMENT',                value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development') }
  { name: 'DOTNET_ENVIRONMENT',                    value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development') }
  { name: 'Logging__LogLevel__Default',            value: 'Information' }
  { name: 'Telemetry__Service',                    value: 'dis-adapter' }
  { name: 'AZURE_CLIENT_ID',                       value: miClientIdLookup }
  { name: 'SQL_CONNECTION',                        secretRef: 'sql-connection' }
  { name: 'SENTRY_DSN',                            secretRef: 'sentry-dsn' }
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection' }
]

var disEnv = inStubMode ? [] : [
  { name: 'Dis__BaseUrl',               value: disBaseUrl }
  { name: 'Dis__TokenUrl',              value: disTokenUrl }
  { name: 'Dis__ClientId',              value: disClientId }
  { name: 'Dis__Scope',                 value: disScope }
  { name: 'Dis__RefreshSkewSeconds',    value: string(disRefreshSkewSeconds) }
  { name: 'Dis__ClientSecret',          secretRef: 'dis-client-secret' }
]

var mergedEnv = concat(baseEnv, disEnv, extraEnvVars)

// ----------------------------------------------------------------------------
//  Container App resource
// ----------------------------------------------------------------------------

resource containerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: resourceName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${userAssignedIdentityId}': {}
    }
  }
  properties: {
    environmentId: containerAppsEnvironmentId
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: secrets
      registries: [
        {
          server: registryServer
          identity: registryIdentityId
        }
      ]
      ingress: {
        // Always internal — only the API calls the DIS adapter, and it does so
        // over the ACA-internal DNS (`<name>.internal.<env>.azurecontainerapps.io`).
        external: false
        targetPort: targetPort
        transport: 'auto'
        allowInsecure: false
        traffic: [
          { weight: 100, latestRevision: true }
        ]
      }
    }
    template: {
      containers: [
        {
          name: 'dis-adapter'
          image: image
          resources: {
            cpu: json(cpu)
            memory: memory
          }
          env: mergedEnv
          probes: [
            {
              type: 'Liveness'
              httpGet: {
                path: '/health/live'
                port: targetPort
              }
              initialDelaySeconds: 10
              periodSeconds: 30
              timeoutSeconds: 3
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: {
                path: '/health/ready'
                port: targetPort
              }
              initialDelaySeconds: 5
              periodSeconds: 10
              timeoutSeconds: 3
              failureThreshold: 3
              successThreshold: 1
            }
            {
              type: 'Startup'
              httpGet: {
                path: '/health/live'
                port: targetPort
              }
              initialDelaySeconds: 2
              periodSeconds: 5
              timeoutSeconds: 3
              failureThreshold: 30
            }
          ]
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          {
            name: 'http-concurrent'
            http: {
              metadata: {
                concurrentRequests: string(scaleConcurrentRequests)
              }
            }
          }
        ]
      }
    }
  }
}

// ----------------------------------------------------------------------------
//  Outputs
// ----------------------------------------------------------------------------

output containerAppName string = containerApp.name
output containerAppId string = containerApp.id
output containerAppInternalFqdn string = '${containerApp.name}.internal.${split(containerAppsEnvironmentId, '/')[8]}.azurecontainerapps.io'
output inStubMode bool = inStubMode
