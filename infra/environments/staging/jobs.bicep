// ============================================================================
//  Vores Pant — ACA Jobs wrapper (staging)  — COMP-008 / TASK-002
// ----------------------------------------------------------------------------
//  Same shape as dev/jobs.bicep, tightened for staging:
//    * retries cut from 2 to 1 — staging is exercised by pipeline smoke tests,
//      a second retry only masks genuine issues we want to catch before prod.
//    * `disAdapterBaseUrl` is expected to be passed through from the env-
//      wide main.bicep (staging is the first env with a live DIS sandbox
//      hook-up).
//    * `needsServiceBus` stays unchanged (dis-drift-check + dlq-drain).
//
//  Why not a loop over a params object: three of the five jobs need slightly
//  different secret / env shapes (DIS-on, SB-on, manual trigger), so five
//  explicit invocations stay clearer than a cleverer loop.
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

@description('DIS adapter internal FQDN — e.g. https://vorespant-dis-adapter-staging-we.internal.<region>.azurecontainerapps.io')
param disAdapterBaseUrl string = ''

var product = 'vorespant'
var environmentName = 'staging'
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
