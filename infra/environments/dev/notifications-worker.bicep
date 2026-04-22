// ============================================================================
//  Vores Pant — Notifications Worker Container App (dev)  — COMP-006 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-notifications-worker-dev-we as a headless, queue-driven
//  worker in the shared ACA environment. No ingress, KEDA scale rule against
//  the `notifications` topic's `notifications-worker` subscription, dev-sized.
//
//  Dev-specific posture:
//    * min 1 / max 2 — we want a warm replica so topic leases stay fresh, but
//      burst capacity is low (dev traffic volume is a trickle).
//    * FCM credentials NOT seeded — push channel runs in stub mode until a
//      dev Firebase project is provisioned.
//    * ACS connection NOT seeded — email + SMS run in stub mode. We log every
//      would-have-sent envelope to Application Insights for visual review.
//    * ACS email-from / sms-from still passed through so the stub-mode check
//      in the code stays symmetric with staging/prod (missing either of the
//      two → stub; present → try to send).
// ============================================================================

targetScope = 'resourceGroup'

@description('Image tag to deploy (short git SHA)')
param imageTag string

@description('Resource id of the shared ACA environment')
param containerAppsEnvironmentId string

@description('Resource id of the notifications-worker user-assigned managed identity')
param workerIdentityId string

@description('Registry login server, e.g. crvorespantshared.azurecr.io')
param registryServer string

@description('Key Vault uri prefix for secret references')
param keyVaultUri string

@description('Key Vault secret name for FCM credentials JSON. Empty = push channel stays in stub mode.')
param fcmCredentialsSecretName string = ''

@description('Key Vault secret name for ACS connection string. Empty = email+SMS stay in stub mode.')
param acsConnectionSecretName string = ''

var product = 'vorespant'
var environmentName = 'dev'
var serviceName = 'notifications-worker'
var location = resourceGroup().location

module worker '../../modules/container-app-worker.bicep' = {
  name: 'notifications-worker-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    serviceName: serviceName
    containerAppsEnvironmentId: containerAppsEnvironmentId
    userAssignedIdentityId: workerIdentityId
    registryIdentityId: workerIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    image: '${registryServer}/${serviceName}:${imageTag}'
    minReplicas: 1
    maxReplicas: 2
    cpu: '0.25'
    memory: '0.5Gi'
    scaleRuleKind: 'subscription'
    scaleTopicName: 'notifications'
    scaleSubscriptionName: 'notifications-worker'
    scaleMessageCount: 100
    fcmCredentialsSecretName: fcmCredentialsSecretName
    acsConnectionSecretName: acsConnectionSecretName
    acsEmailFrom: ''   // dev: no from-address configured ⇒ email stays in stub mode
    acsSmsFrom: ''     // dev: no sender-id configured     ⇒ SMS stays in stub mode
    extraEnvVars: [
      { name: 'GIT_SHA', value: imageTag }
    ]
  }
}

output containerAppName string = worker.outputs.containerAppName
output containerAppId string = worker.outputs.containerAppId
