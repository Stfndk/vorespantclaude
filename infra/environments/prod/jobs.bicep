// ============================================================================
//  Vores Pant — ACA Jobs wrapper (prod)  — COMP-008 / TASK-002
// ----------------------------------------------------------------------------
//  Same shape as staging/jobs.bicep, production-tuned:
//    * retries stay at 1 — enough to absorb a single transient failure, not
//      enough to hide a real outage from the Jobs.FailureRate.High alert.
//    * `replicaTimeoutSeconds` matches the appsettings.json overrides exactly
//      so the ACA wall-clock and the in-image dispatcher timeout agree (no
//      silent SIGTERM race).
//    * manual dlq-drain keeps retries at 0 — the on-call engineer is the loop.
//    * `disAdapterBaseUrl` is REQUIRED in prod — a production run that falls
//      back to stub mode would write zero rows into vp.Chain/Store/Sku and
//      trigger downstream alarms. Guard that at the call site (main.bicep)
//      by refusing to set `deployJobs=true` when `disAdapterBaseUrl` is empty.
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

@description('DIS adapter internal FQDN — e.g. https://vorespant-dis-adapter-prod-we.internal.<region>.azurecontainerapps.io. REQUIRED in prod.')
param disAdapterBaseUrl string

var product = 'vorespant'
var environmentName = 'prod'
var location = resourceGroup().location
var image = '${registryServer}/vorespant-jobs:${imageTag}'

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
    cronExpression: '0 0 * * *'
    replicaTimeoutSeconds: 2700
    replicaRetryLimit: 1
    needsServiceBus: false
    disBaseUrl: disAdapterBaseUrl
  }
}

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
    cronExpression: '15 0 * * *'
    replicaTimeoutSeconds: 900
    replicaRetryLimit: 1
    needsServiceBus: false
  }
}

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
    cronExpression: '30 1 * * 0'
    replicaTimeoutSeconds: 2700
    replicaRetryLimit: 1
    needsServiceBus: false
  }
}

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
    cronExpression: '0 * * * *'
    replicaTimeoutSeconds: 300
    replicaRetryLimit: 1
    needsServiceBus: true
    disBaseUrl: disAdapterBaseUrl
  }
}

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
    replicaTimeoutSeconds: 1800
    replicaRetryLimit: 0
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
