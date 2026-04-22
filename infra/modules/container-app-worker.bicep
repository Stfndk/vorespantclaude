// ============================================================================
//  Vores Pant — Container App module for queue-driven workers (COMP-006 / TASK-003)
// ----------------------------------------------------------------------------
//  Sister module to container-app.bicep but tailored for workers without an
//  HTTP surface. Differences vs the API-style module:
//
//    * No ingress — the container is reachable only via the Service Bus data
//      plane. The Bicep explicitly omits the `ingress` block so ACA won't open
//      a listener and won't surface an FQDN.
//    * No HTTP probes — workers are headless. ACA restarts the container if
//      the main process exits non-zero. A liveness/readiness endpoint can be
//      added later (see the `extraProbes` pattern in the API module) without
//      breaking this one.
//    * KEDA `azure-servicebus` scale rule against a topic subscription or a
//      queue, with pluggable messageCount + connection-string-from-env auth.
//      Supports both connection-string auth (today) and Managed-Identity auth
//      (via the `scaleIdentityId` param) for when the worker moves to MI
//      data-plane access.
//    * Default sizing is lighter than the API — min 1 max 5, 0.5 CPU / 1 Gi
//      memory — because workers bill per active replica and are latency-
//      insensitive. Per-env overrides still welcome.
//
//  Consumers:
//    * environments/dev/notifications-worker.bicep
//    * environments/staging/notifications-worker.bicep
//    * environments/prod/notifications-worker.bicep
//
//  Future consumers: the jobs worker (COMP-008) will reuse this module with
//  scaleRuleKind = 'queue' against the `jobs` queue once it exists.
// ============================================================================

@description('Azure region (must match the ACA environment region)')
param location string

@description('Product short-name — used in resource naming (e.g. "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Logical service name (e.g. "notifications-worker"). Forms the Container App name together with product/env.')
param serviceName string

@description('Existing Container Apps environment resource id')
param containerAppsEnvironmentId string

@description('Full ACR image reference, e.g. crvorespantshared.azurecr.io/notifications-worker:{tag}')
param image string

@description('Resource id of the user-assigned managed identity the app runs under')
param userAssignedIdentityId string

@description('ACR pull identity — typically the same as userAssignedIdentityId')
param registryIdentityId string

@description('ACR login server (e.g. crvorespantshared.azurecr.io)')
param registryServer string

@description('Key Vault resource uri prefix for secret references, e.g. https://kv-vorespant-prod.vault.azure.net')
param keyVaultUri string

@description('Min replica count. 1 keeps a subscriber warm so topic message leases do not go stale.')
@minValue(0)
param minReplicas int = 1

@description('Max replica count. KEDA scales up to this on queue-length bursts.')
@minValue(1)
param maxReplicas int = 5

@description('CPU cores per replica')
param cpu string = '0.5'

@description('Memory per replica (Gi)')
param memory string = '1Gi'

// ----------------------------------------------------------------------------
//  Scale rule parameters — KEDA `azure-servicebus` trigger
// ----------------------------------------------------------------------------

@description('KEDA Service Bus scaler kind. "subscription" scales on a topic subscription backlog (use topicName + subscriptionName). "queue" scales on a queue backlog (use queueName).')
@allowed([ 'subscription', 'queue' ])
param scaleRuleKind string = 'subscription'

@description('Service Bus topic name (required when scaleRuleKind = subscription).')
param scaleTopicName string = ''

@description('Service Bus subscription name (required when scaleRuleKind = subscription).')
param scaleSubscriptionName string = ''

@description('Service Bus queue name (required when scaleRuleKind = queue).')
param scaleQueueName string = ''

@description('Backlog threshold per replica. KEDA spawns 1 replica per N pending messages on the target entity.')
@minValue(1)
param scaleMessageCount int = 100

@description('Environment variable name that holds the Service Bus connection string. Used by KEDA to poll backlog — same secret the worker uses for data-plane access today.')
param scaleConnectionEnvVar string = 'SERVICEBUS_CONNECTION'

// ----------------------------------------------------------------------------
//  Per-channel configuration surface
// ----------------------------------------------------------------------------

@description('Key Vault secret name for FCM_CREDENTIALS_JSON. Leave empty to run the push channel in stub mode.')
param fcmCredentialsSecretName string = ''

@description('Key Vault secret name for the Azure Communication Services connection string. Leave empty to run email+SMS in stub mode.')
param acsConnectionSecretName string = ''

@description('Plain value for ACS_EMAIL_FROM (not a secret — a verified ACS sender address like donotreply@mail.vorespant.dk).')
param acsEmailFrom string = ''

@description('Plain value for ACS_SMS_FROM (not a secret — an ACS-registered alphanumeric sender ID like VORESPANT).')
param acsSmsFrom string = ''

@description('Additional environment variables to surface to the container')
param extraEnvVars array = []

@description('Tag block applied to the Container App resource')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
  Component: 'COMP-006'
  Role: 'queue-worker'
}

// ----------------------------------------------------------------------------
//  Derived values
// ----------------------------------------------------------------------------

var resourceName = '${product}-${serviceName}-${environmentName}-we'

// KEDA needs the MI's client-id to pick the right identity when several are
// attached. We only attach one today, but surface it explicitly — cheap
// insurance in case the worker picks up a second MI later.
var miClientIdLookup = reference(userAssignedIdentityId, '2023-01-31').clientId

// ----------------------------------------------------------------------------
//  Scale rule — computed from the parameters above so a single module supports
//  both topic-subscription and queue-based scaling.
// ----------------------------------------------------------------------------

var subscriptionScaleRule = {
  name: 'service-bus-subscription'
  custom: {
    type: 'azure-servicebus'
    metadata: {
      topicName: scaleTopicName
      subscriptionName: scaleSubscriptionName
      messageCount: string(scaleMessageCount)
      // connectionFromEnv instructs KEDA to read the connection string from the
      // container's environment — which resolves via the `scaleConnectionEnvVar`
      // secretRef below. No plaintext secret in the template.
      connectionFromEnv: scaleConnectionEnvVar
    }
  }
}

var queueScaleRule = {
  name: 'service-bus-queue'
  custom: {
    type: 'azure-servicebus'
    metadata: {
      queueName: scaleQueueName
      messageCount: string(scaleMessageCount)
      connectionFromEnv: scaleConnectionEnvVar
    }
  }
}

var scaleRule = scaleRuleKind == 'subscription' ? subscriptionScaleRule : queueScaleRule

// ----------------------------------------------------------------------------
//  Key Vault secret references — resolved at container start. Optional refs
//  (FCM / ACS) are only attached if their secret-name parameters are set. A
//  missing secret means the corresponding channel falls back to stub mode,
//  which is the documented developer / early-staging posture.
// ----------------------------------------------------------------------------

var kvSecretNames = {
  sql: 'Sql-ConnectionString'
  servicebus: 'ServiceBus-Connection'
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
]

var fcmSecret = empty(fcmCredentialsSecretName) ? [] : [
  {
    name: 'fcm-credentials-json'
    keyVaultUrl: '${keyVaultUri}/secrets/${fcmCredentialsSecretName}'
    identity: userAssignedIdentityId
  }
]

var acsSecret = empty(acsConnectionSecretName) ? [] : [
  {
    name: 'acs-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/${acsConnectionSecretName}'
    identity: userAssignedIdentityId
  }
]

var secrets = concat(requiredSecrets, fcmSecret, acsSecret)

// ----------------------------------------------------------------------------
//  Environment variables — base set is always present. Channel-specific ones
//  are only appended when their secret / value is configured, so an un-
//  configured channel never sees a blank env var that would confuse the
//  "has it been set?" check inside the worker.
// ----------------------------------------------------------------------------

var baseEnv = [
  { name: 'DOTNET_ENVIRONMENT',                value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development') }
  { name: 'ASPNETCORE_ENVIRONMENT',            value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development') }
  { name: 'Logging__LogLevel__Default',        value: 'Information' }
  { name: 'Telemetry__Service',                value: serviceName }
  { name: 'AZURE_CLIENT_ID',                   value: miClientIdLookup }
  { name: 'SQL_CONNECTION',                    secretRef: 'sql-connection' }
  { name: scaleConnectionEnvVar,               secretRef: 'servicebus-connection' }
  { name: 'SENTRY_DSN',                        secretRef: 'sentry-dsn' }
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection' }
  { name: 'SERVICEBUS_NOTIFICATIONS_QUEUE',    value: scaleRuleKind == 'queue' ? scaleQueueName : scaleTopicName }
]

var fcmEnv = empty(fcmCredentialsSecretName) ? [] : [
  { name: 'FCM_CREDENTIALS_JSON', secretRef: 'fcm-credentials-json' }
]

var acsConnectionEnv = empty(acsConnectionSecretName) ? [] : [
  { name: 'ACS_CONNECTION', secretRef: 'acs-connection' }
]

var acsEmailFromEnv = empty(acsEmailFrom) ? [] : [
  { name: 'ACS_EMAIL_FROM', value: acsEmailFrom }
]

var acsSmsFromEnv = empty(acsSmsFrom) ? [] : [
  { name: 'ACS_SMS_FROM', value: acsSmsFrom }
]

var mergedEnv = concat(baseEnv, fcmEnv, acsConnectionEnv, acsEmailFromEnv, acsSmsFromEnv, extraEnvVars)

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
      // Deliberately no `ingress` block — this is a headless worker. ACA
      // detects the absence and refrains from creating an HTTP listener.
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
          // No HTTP probes: the worker has no HTTP surface. ACA restarts the
          // container on process exit (unhandled exception / crash). If / when
          // the worker exposes a /health endpoint on a side port, add a
          // `type: 'Liveness'` probe via a Bicep param rather than forking
          // this module.
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [ scaleRule ]
      }
    }
  }
}

// ----------------------------------------------------------------------------
//  Outputs
// ----------------------------------------------------------------------------

output containerAppName string = containerApp.name
output containerAppId string = containerApp.id
output containerAppPrincipalId string = userAssignedIdentityId
