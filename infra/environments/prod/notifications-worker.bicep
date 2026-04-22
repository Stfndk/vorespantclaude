// ============================================================================
//  Vores Pant — Notifications Worker Container App (prod)  — COMP-006 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-notifications-worker-prod-we. This is the production
//  instance that actually sends push / email / SMS to retail staff at 1100+
//  stores, so the posture is the most aggressive:
//
//    * min 2 / max 5 replicas — always at least one warm spare so a single
//      replica restart doesn't pause the queue drain.
//    * 0.5 CPU / 1 Gi memory per replica (matches staging; sizing proven there).
//    * messageCount 100 — KEDA polls ~every 30s, so under a burst we ramp to
//      max replicas within ~90s (the task gotcha explicitly calls this out:
//      ACA's queue-length trigger samples every ~30s, so burst response is
//      not instant).
//
//  Channel posture:
//    * FCM real — uses the prod Firebase project service-account JSON stored
//      in Key Vault as `Fcm-CredentialsJson`.
//    * ACS real — uses the prod Communication Services connection stored as
//      `Acs-Connection`.
//    * ACS email-from = `donotreply@mail.vorespant.dk` (verified sender on
//      the production ACS email domain).
//    * ACS SMS sender-id = `VORESPANT` (registered with the DK SMS regulator
//      as our production alphanumeric sender).
//
//  Any deviation from these defaults should go through a controlled change —
//  mis-addressed email or SMS goes to live retail partners.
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

@description('Key Vault secret name for FCM credentials JSON.')
param fcmCredentialsSecretName string = 'Fcm-CredentialsJson'

@description('Key Vault secret name for ACS connection string.')
param acsConnectionSecretName string = 'Acs-Connection'

@description('Verified ACS email sender for production. Must match a sender registered on the prod ACS email domain.')
param acsEmailFrom string = 'donotreply@mail.vorespant.dk'

@description('ACS SMS sender ID for production. Registered with the DK SMS regulator as our alphanumeric sender.')
param acsSmsFrom string = 'VORESPANT'

var product = 'vorespant'
var environmentName = 'prod'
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
    minReplicas: 2
    maxReplicas: 5
    cpu: '0.5'
    memory: '1Gi'
    scaleRuleKind: 'subscription'
    scaleTopicName: 'notifications'
    scaleSubscriptionName: 'notifications-worker'
    scaleMessageCount: 100
    fcmCredentialsSecretName: fcmCredentialsSecretName
    acsConnectionSecretName: acsConnectionSecretName
    acsEmailFrom: acsEmailFrom
    acsSmsFrom: acsSmsFrom
    extraEnvVars: [
      { name: 'GIT_SHA', value: imageTag }
    ]
  }
}

output containerAppName string = worker.outputs.containerAppName
output containerAppId string = worker.outputs.containerAppId
