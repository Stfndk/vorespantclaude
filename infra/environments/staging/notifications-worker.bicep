// ============================================================================
//  Vores Pant — Notifications Worker Container App (staging)  — COMP-006 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-notifications-worker-staging-we. Staging mirrors
//  production as closely as budget allows — real FCM credentials, real ACS
//  connection, real sender addresses — but at smaller replica / CPU ceilings
//  so the burst profile is distinct.
//
//  Sizing:
//    * min 1 / max 3 replicas
//    * 0.5 CPU / 1 Gi memory per replica
//    * messageCount 100 (same as prod — keeps scale behaviour comparable)
//
//  Channel posture: FCM + ACS both configured. ACS_EMAIL_FROM + ACS_SMS_FROM
//  use staging-specific sender addresses so misdirected traffic is obvious in
//  downstream monitoring (the staging addresses are NOT routed to retail
//  stores — they land in a dedicated inbox/phone the QA team owns).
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

@description('Verified ACS email sender address for staging. Default hits the QA inbox, never a live store.')
param acsEmailFrom string = 'donotreply@staging.mail.vorespant.dk'

@description('ACS SMS sender ID for staging. Pre-registered with the DK SMS regulator under a staging label.')
param acsSmsFrom string = 'VPSTG'

var product = 'vorespant'
var environmentName = 'staging'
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
    maxReplicas: 3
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
