// ============================================================================
//  Vores Pant — Container App module  (COMP-005 / TASK-004)
// ----------------------------------------------------------------------------
//  Parameterised module used for every backend service on Vores Pant. It
//  deploys a single Azure Container App bound to the shared ACA environment,
//  with a user-assigned managed identity, Key Vault secret references, scale
//  rules, health probes and diagnostic settings.
//
//  Defaults match the operations standard:
//    * single revision mode
//    * internal ingress (APIM is the sole caller)
//    * http-concurrent 50 scale rule, min 2 / max 20 replicas
//    * cpu 1.0 / memory 2Gi
//    * probes against /health/live + /health/ready
//
//  Consumers:
//    * environments/dev/api.bicep
//    * environments/staging/api.bicep
//    * environments/prod/api.bicep
// ============================================================================

@description('Azure region (must match the ACA environment region)')
param location string

@description('Product short-name — used in resource naming (e.g. "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Logical service name (e.g. "api", "dis-adapter", "notifications-worker")')
param serviceName string

@description('Existing Container Apps environment resource id')
param containerAppsEnvironmentId string

@description('Full ACR image reference, e.g. cr{product}{env}we.azurecr.io/api:{tag}')
param image string

@description('Resource id of the user-assigned managed identity the app runs under')
param userAssignedIdentityId string

@description('ACR pull identity — typically the same as userAssignedIdentityId')
param registryIdentityId string

@description('ACR login server (e.g. crvorespantshared.azurecr.io)')
param registryServer string

@description('Key Vault resource uri prefix for secret references, e.g. https://kv-vorespant-prod.vault.azure.net')
param keyVaultUri string

@description('Exposed HTTP port inside the container')
param targetPort int = 8080

@description('Ingress mode — external for front-facing apps, internal for APIM-only')
@allowed([ 'internal', 'external' ])
param ingressExposure string = 'internal'

@description('Min replica count')
@minValue(0)
param minReplicas int = 2

@description('Max replica count')
@minValue(1)
param maxReplicas int = 20

@description('HTTP concurrent requests per replica (scale trigger)')
param scaleConcurrentRequests int = 50

@description('CPU cores per replica')
param cpu string = '1.0'

@description('Memory per replica (Gi)')
param memory string = '2Gi'

@description('Additional environment variables to surface to the container')
param extraEnvVars array = []

@description('Tag block applied to the Container App resource')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Key Vault secret references — one per secret the app needs at runtime.
//  A reference resolves at container start; if the identity lacks permission
//  the container fails to start, which is the behaviour we want.
// ----------------------------------------------------------------------------

var kvSecretNames = {
  sql: 'Sql-ConnectionString'
  redis: 'Redis-Connection'
  servicebus: 'ServiceBus-Connection'
  sentry: 'Sentry-Dsn'
  appInsights: 'ApplicationInsights-ConnectionString'
  jwt: 'Jwt-SigningKey'
}

var secrets = [
  {
    name: 'sql-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.sql}'
    identity: userAssignedIdentityId
  }
  {
    name: 'redis-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.redis}'
    identity: userAssignedIdentityId
  }
  {
    name: 'servicebus-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.servicebus}'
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
  {
    name: 'jwt-signing-key'
    keyVaultUrl: '${keyVaultUri}/secrets/${kvSecretNames.jwt}'
    identity: userAssignedIdentityId
  }
]

var baseEnv = [
  { name: 'ASPNETCORE_ENVIRONMENT',            value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development') }
  { name: 'Logging__LogLevel__Default',        value: 'Information' }
  { name: 'Telemetry__Service',                value: serviceName }
  { name: 'SQL_CONNECTION',                    secretRef: 'sql-connection' }
  { name: 'REDIS_CONNECTION',                  secretRef: 'redis-connection' }
  { name: 'SERVICEBUS_CONNECTION',             secretRef: 'servicebus-connection' }
  { name: 'SENTRY_DSN',                        secretRef: 'sentry-dsn' }
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection' }
  { name: 'JWT_SIGNING_KEY',                   secretRef: 'jwt-signing-key' }
]

var mergedEnv = concat(baseEnv, extraEnvVars)

var resourceName = '${product}-${serviceName}-${environmentName}-we'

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
        external: ingressExposure == 'external'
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
          name: serviceName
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

output containerAppName string = containerApp.name
output containerAppFqdn string = containerApp.properties.configuration.ingress.fqdn
output containerAppInternalFqdn string = '${containerApp.name}.internal.${split(containerAppsEnvironmentId, '/')[8]}.azurecontainerapps.io'
