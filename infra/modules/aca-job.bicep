// ============================================================================
//  Vores Pant — Container Apps Job: scheduled workloads  (COMP-008 / TASK-002)
// ----------------------------------------------------------------------------
//  Provisions one ACA Job resource, parameterised by name, schedule, and the
//  JOB_NAME env var. Per-env `jobs.bicep` wrappers invoke this module once per
//  scheduled job in the catalogue:
//
//      master-data-sync    schedule  0 0 * * *    (nightly DIS sync)
//      kpi-aggregate       schedule  15 0 * * *   (nightly KPI rollup)
//      retention-sweep     schedule  30 1 * * 0   (weekly GDPR purge)
//      dis-drift-check     schedule  0 * * * *    (hourly drift probe)
//      dlq-drain           manual                 (on-call-triggered)
//
//  Why one module per job resource, not one module that emits all five:
//  it keeps the per-env wrapper readable (5 explicit invocations beat a loop
//  over a params object when three of the five need slightly different secrets
//  and env vars), and matches the convention established by the migrate job.
//
//  Auth posture
//  ------------
//  Every scheduled job runs under the same user-assigned MI the notifications
//  worker uses (`vorespant-jobs-{env}-mi`). It carries:
//    * AcrPull on the shared ACR
//    * Key Vault Secrets User on the per-env vault (Sql, Sentry, App Insights
//      connection string, optional Service Bus connection)
//    * AAD login in the SQL DB (DbUp-managed, member of the app group)
//    * Azure Service Bus Data Sender/Receiver on the `notifications` namespace
//      (only used by dis-drift-check and dlq-drain)
//
//  CRON expressions are UTC. Translations:
//    0 0 * * *   → 00:00 UTC → 02:00 Copenhagen winter (CET), 02:00 CEST summer
//    15 0 * * *  → 00:15 UTC → 02:15 Copenhagen winter, 02:15 summer
//    30 1 * * 0  → 01:30 UTC Sun → 02:30 winter Sun, 03:30 summer Sun
//    0 * * * *   → every hour on the hour
//
//  Consumers:
//    * environments/dev/jobs.bicep
//    * environments/staging/jobs.bicep
//    * environments/prod/jobs.bicep
// ============================================================================

@description('Azure region (must match the ACA environment region)')
param location string

@description('Product short-name (usually "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Logical job name — used both as the JOB_NAME env var and the resource-name suffix (kebab-case, e.g. "master-data-sync")')
param jobName string

@description('Existing Container Apps environment resource id')
param containerAppsEnvironmentId string

@description('Full ACR image reference, e.g. crvorespantshared.azurecr.io/vorespant-jobs:{tag}')
param image string

@description('Resource id of the user-assigned managed identity the job runs under')
param userAssignedIdentityId string

@description('ACR pull identity — typically the same as userAssignedIdentityId')
param registryIdentityId string

@description('ACR login server (e.g. crvorespantshared.azurecr.io)')
param registryServer string

@description('Key Vault uri prefix for secret references, e.g. https://kv-vorespant-prod.vault.azure.net')
param keyVaultUri string

@description('Trigger type — "Schedule" for CRON-driven jobs, "Manual" for on-demand (dlq-drain)')
@allowed([ 'Schedule', 'Manual' ])
param triggerType string = 'Schedule'

@description('UTC CRON expression (required when triggerType is Schedule). ACA Jobs uses the 5-field unix format.')
param cronExpression string = ''

@description('Maximum wall-clock seconds for a single run before ACA terminates it as failed. ACA Consumption plan hard limit is 3600.')
@minValue(60)
@maxValue(3600)
param replicaTimeoutSeconds int = 1800

@description('Automatic retry attempts on failure. Scheduled jobs can tolerate a retry; dlq-drain is manual so keep retries low.')
@minValue(0)
@maxValue(5)
param replicaRetryLimit int = 1

@description('CPU cores per replica — jobs are single-threaded so 0.5 is plenty')
param cpu string = '0.5'

@description('Memory per replica')
param memory string = '1Gi'

@description('Set true to wire SERVICEBUS_CONNECTION from Key Vault (dis-drift-check + dlq-drain only)')
param needsServiceBus bool = false

@description('Optional DIS adapter internal FQDN to expose as DIS_BASE_URL env var (master-data-sync + dis-drift-check only)')
param disBaseUrl string = ''

@description('Optional overrides for Jobs:Overrides:<jobName>:TimeoutSeconds — when empty, the image default from appsettings.json wins')
param jobTimeoutOverrideSeconds int = 0

@description('Tags applied to the Container Apps Job')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
  Component: 'COMP-008'
  Role: 'scheduled-job'
  JobName: jobName
}

// ----------------------------------------------------------------------------
//  Derived values
// ----------------------------------------------------------------------------

var resourceName = '${product}-jobs-${jobName}-${environmentName}-we'

// The in-image JobRunner uses ICorrelationAccessor which falls back on
// GIT_SHA for the Version tag; the CI pipeline injects this at image-build
// time (--build-arg GIT_SHA=$GITHUB_SHA).
var miClientIdLookup = reference(userAssignedIdentityId, '2023-01-31').clientId

// The Service Bus secret is only attached when the job needs it. Keeping the
// env + secrets array branch-free by conditionally concatenating matches the
// optional-secret pattern used by container-app-worker.bicep.
var sbSecretRef = needsServiceBus ? [
  {
    name: 'servicebus-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/ServiceBus-ConnectionString'
    identity: userAssignedIdentityId
  }
] : []

var baseSecrets = [
  {
    name: 'sql-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/Sql-ConnectionString'
    identity: userAssignedIdentityId
  }
  {
    name: 'appinsights-connection'
    keyVaultUrl: '${keyVaultUri}/secrets/ApplicationInsights-ConnectionString'
    identity: userAssignedIdentityId
  }
  {
    name: 'sentry-dsn'
    keyVaultUrl: '${keyVaultUri}/secrets/Sentry-Dsn'
    identity: userAssignedIdentityId
  }
]

var secrets = concat(baseSecrets, sbSecretRef)

var sbEnv = needsServiceBus ? [
  { name: 'SERVICEBUS_CONNECTION', secretRef: 'servicebus-connection' }
] : []

var disEnv = empty(disBaseUrl) ? [] : [
  { name: 'DIS_BASE_URL', value: disBaseUrl }
]

var timeoutOverrideEnv = jobTimeoutOverrideSeconds > 0 ? [
  {
    // Binds to Jobs:Overrides:<jobName>:TimeoutSeconds via .NET double-underscore syntax.
    name: 'Jobs__Overrides__${jobName}__TimeoutSeconds'
    value: string(jobTimeoutOverrideSeconds)
  }
] : []

var baseEnv = [
  {
    name: 'JOB_NAME'
    value: jobName
  }
  {
    name: 'AZURE_CLIENT_ID'
    value: miClientIdLookup
  }
  {
    name: 'DOTNET_ENVIRONMENT'
    value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development')
  }
  {
    name: 'SQL_CONNECTION'
    secretRef: 'sql-connection'
  }
  {
    name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
    secretRef: 'appinsights-connection'
  }
  {
    name: 'SENTRY_DSN'
    secretRef: 'sentry-dsn'
  }
  {
    name: 'Telemetry__Service'
    value: 'vorespant-jobs'
  }
]

var containerEnv = concat(baseEnv, sbEnv, disEnv, timeoutOverrideEnv)

// ----------------------------------------------------------------------------
//  Container Apps Job
// ----------------------------------------------------------------------------
//
//  Scheduled jobs: ACA evaluates the CRON expression against UTC. We set
//  parallelism + replicaCompletionCount to 1 because every job is inherently
//  single-instance (same journal row, same outbox lease, same DIS endpoint).
//  A duplicate fire from a rollover would get serialised by the idempotency
//  contract on each IJob implementation.
//
//  Manual jobs (dlq-drain): the same shape, just a different trigger — the
//  on-call engineer runs `az containerapp job start` from a runbook.
//
resource job 'Microsoft.App/jobs@2024-03-01' = {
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
      triggerType: triggerType
      replicaTimeout: replicaTimeoutSeconds
      replicaRetryLimit: replicaRetryLimit
      scheduleTriggerConfig: triggerType == 'Schedule' ? {
        cronExpression: cronExpression
        parallelism: 1
        replicaCompletionCount: 1
      } : null
      manualTriggerConfig: triggerType == 'Manual' ? {
        parallelism: 1
        replicaCompletionCount: 1
      } : null
      secrets: secrets
      registries: [
        {
          server: registryServer
          identity: registryIdentityId
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'job'
          image: image
          resources: {
            cpu: json(cpu)
            memory: memory
          }
          env: containerEnv
        }
      ]
    }
  }
}

output jobName string = job.name
output jobId string = job.id
output jobResourceName string = resourceName
