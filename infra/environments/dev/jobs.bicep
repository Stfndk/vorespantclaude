// ============================================================================
//  Vores Pant — ACA Jobs wrapper (dev)  — COMP-008 / TASK-002
// ----------------------------------------------------------------------------
//  Invokes infra/modules/aca-job.bicep once per logical job in the catalogue:
//
//      master-data-sync    schedule  0 0 * * *    (nightly DIS sync)
//      kpi-aggregate       schedule  15 0 * * *   (nightly KPI rollup)
//      retention-sweep     schedule  30 1 * * 0   (weekly GDPR purge)
//      dis-drift-check     schedule  0 * * * *    (hourly drift probe)
//      dlq-drain           manual                 (on-call-triggered)
//
//  Dev posture:
//    * DIS config is NOT seeded yet (the dis-adapter itself runs in stub mode
//      in dev) — we still pass `disBaseUrl` through for `master-data-sync` and
//      `dis-drift-check` so the adapter's stub response is what the job sees.
//      When the param is empty upstream, the jobs module omits the env var and
//      the in-image default from appsettings.json wins (which logs `[stub]`).
//    * `needsServiceBus` is true only for `dis-drift-check` (publishes drift
//      events) and `dlq-drain` (reads DLQ messages). The other three jobs never
//      touch Service Bus.
//    * retries tuned permissively (2) in dev so a flaky stub doesn't page the
//      team on a transient — staging/prod tighten this to 1.
// ============================================================================

targetScope = 'resourceGroup'

@description('Image tag to deploy (short git SHA)')
param imageTag string

@description('Resource id of the shared ACA environment')
param containerAppsEnvironmentId string

@description('Resource id of the jobs user-assigned managed identity')
param jobsIdentityId string

@description('Registry login server, e.g. crvorespantshared.azurecr.io')
param registryServer string

@description('Key Vault uri prefix for secret references')
param keyVaultUri string

@description('DIS adapter internal FQDN — e.g. https://vorespant-dis-adapter-dev-we.internal.<region>.azurecontainerapps.io. Empty in dev until COMP-007 TASK-003 lands.')
param disAdapterBaseUrl string = ''

var product = 'vorespant'
var environmentName = 'dev'
var location = resourceGroup().location
var image = '${registryServer}/vorespant-jobs:${imageTag}'

// ---------------------------------------------------------------------------
//  master-data-sync — nightly DIS master-data MERGE
// ---------------------------------------------------------------------------
module masterDataSync '../../modules/aca-job.bicep' = {
  name: 'job-master-data-sync-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    jobName: 'master-data-sync'
    containerAppsEnvironmentId: containerAppsEnvironmentId
    image: image
    userAssignedIdentityId: jobsIdentityId
    registryIdentityId: jobsIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    triggerType: 'Schedule'
    cronExpression: '0 0 * * *'      // 02:00 Copenhagen winter
    replicaTimeoutSeconds: 2700       // matches Jobs:Overrides:master-data-sync
    replicaRetryLimit: 2
    needsServiceBus: false
    disBaseUrl: disAdapterBaseUrl
  }
}

// ---------------------------------------------------------------------------
//  kpi-aggregate — nightly KPI rollup into vp.KpiDaily
// ---------------------------------------------------------------------------
module kpiAggregate '../../modules/aca-job.bicep' = {
  name: 'job-kpi-aggregate-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    jobName: 'kpi-aggregate'
    containerAppsEnvironmentId: containerAppsEnvironmentId
    image: image
    userAssignedIdentityId: jobsIdentityId
    registryIdentityId: jobsIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    triggerType: 'Schedule'
    cronExpression: '15 0 * * *'     // 02:15 Copenhagen winter
    replicaTimeoutSeconds: 900        // matches Jobs:Overrides:kpi-aggregate
    replicaRetryLimit: 2
    needsServiceBus: false
  }
}

// ---------------------------------------------------------------------------
//  retention-sweep — weekly GDPR purge
// ---------------------------------------------------------------------------
module retentionSweep '../../modules/aca-job.bicep' = {
  name: 'job-retention-sweep-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    jobName: 'retention-sweep'
    containerAppsEnvironmentId: containerAppsEnvironmentId
    image: image
    userAssignedIdentityId: jobsIdentityId
    registryIdentityId: jobsIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    triggerType: 'Schedule'
    cronExpression: '30 1 * * 0'     // 02:30 Sunday Copenhagen winter
    replicaTimeoutSeconds: 2700       // matches Jobs:Overrides:retention-sweep
    replicaRetryLimit: 2
    needsServiceBus: false
  }
}

// ---------------------------------------------------------------------------
//  dis-drift-check — hourly DIS fingerprint comparison + drift event publish
// ---------------------------------------------------------------------------
module disDriftCheck '../../modules/aca-job.bicep' = {
  name: 'job-dis-drift-check-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    jobName: 'dis-drift-check'
    containerAppsEnvironmentId: containerAppsEnvironmentId
    image: image
    userAssignedIdentityId: jobsIdentityId
    registryIdentityId: jobsIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    triggerType: 'Schedule'
    cronExpression: '0 * * * *'      // every hour on the hour (UTC)
    replicaTimeoutSeconds: 300        // matches Jobs:Overrides:dis-drift-check
    replicaRetryLimit: 2
    needsServiceBus: true
    disBaseUrl: disAdapterBaseUrl
  }
}

// ---------------------------------------------------------------------------
//  dlq-drain — manual, on-call-triggered
// ---------------------------------------------------------------------------
module dlqDrain '../../modules/aca-job.bicep' = {
  name: 'job-dlq-drain-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    jobName: 'dlq-drain'
    containerAppsEnvironmentId: containerAppsEnvironmentId
    image: image
    userAssignedIdentityId: jobsIdentityId
    registryIdentityId: jobsIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    triggerType: 'Manual'
    cronExpression: ''
    replicaTimeoutSeconds: 1800       // default 30 min
    replicaRetryLimit: 0              // manual runs do not auto-retry
    needsServiceBus: true
  }
}

output jobNames array = [
  masterDataSync.outputs.jobName
  kpiAggregate.outputs.jobName
  retentionSweep.outputs.jobName
  disDriftCheck.outputs.jobName
  dlqDrain.outputs.jobName
]
output masterDataSyncJobId string = masterDataSync.outputs.jobId
output kpiAggregateJobId string = kpiAggregate.outputs.jobId
output retentionSweepJobId string = retentionSweep.outputs.jobId
output disDriftCheckJobId string = disDriftCheck.outputs.jobId
output dlqDrainJobId string = dlqDrain.outputs.jobId
