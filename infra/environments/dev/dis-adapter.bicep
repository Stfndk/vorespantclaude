// ============================================================================
//  Vores Pant — DIS Adapter Container App (dev)  — COMP-007 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-dis-adapter-dev-we into the shared ACA environment.
//  Internal ingress only (API calls the adapter via ACA-internal DNS).
//
//  Dev posture:
//    * min 1 / max 2 — enough to keep the token cache warm, burst is low
//      (dev traffic is a trickle, and each DIS call is slow enough that two
//      replicas cover any imagined dev load without scale events).
//    * DIS config NOT seeded — the adapter runs in stub mode (in-memory DTOs).
//      Flip this on by passing disBaseUrl / disTokenUrl / disClientId /
//      disClientSecretName once the upstream DIS sandbox account is handed
//      over by DRS ops. Until then the /dis/* endpoints return canned data
//      and the Polly pipelines stay idle.
// ============================================================================

targetScope = 'resourceGroup'

@description('Image tag to deploy (short git SHA)')
param imageTag string

@description('Resource id of the shared ACA environment')
param containerAppsEnvironmentId string

@description('Resource id of the DIS-adapter user-assigned managed identity')
param disAdapterIdentityId string

@description('Registry login server, e.g. crvorespantshared.azurecr.io')
param registryServer string

@description('Key Vault uri prefix for secret references')
param keyVaultUri string

@description('Upstream DIS facade base URL. Empty = stub mode (dev default).')
param disBaseUrl string = ''

@description('DIS OAuth2 token endpoint. Empty = stub mode (dev default).')
param disTokenUrl string = ''

@description('DIS OAuth2 client id. Empty = stub mode (dev default).')
param disClientId string = ''

@description('DIS OAuth2 scope. Defaults to api://dis/.default.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name for the DIS OAuth2 client secret. Empty = stub mode (dev default).')
param disClientSecretName string = ''

var product = 'vorespant'
var environmentName = 'dev'
var location = resourceGroup().location

module adapter '../../modules/dis-adapter.bicep' = {
  name: 'dis-adapter-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    containerAppsEnvironmentId: containerAppsEnvironmentId
    userAssignedIdentityId: disAdapterIdentityId
    registryIdentityId: disAdapterIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    image: '${registryServer}/dis-adapter:${imageTag}'
    targetPort: 8080
    minReplicas: 1
    maxReplicas: 2
    scaleConcurrentRequests: 30
    cpu: '0.5'
    memory: '1Gi'
    disBaseUrl: disBaseUrl
    disTokenUrl: disTokenUrl
    disClientId: disClientId
    disScope: disScope
    disClientSecretName: disClientSecretName
    disRefreshSkewSeconds: 60
    extraEnvVars: [
      { name: 'GIT_SHA', value: imageTag }
    ]
  }
}

output containerAppName string = adapter.outputs.containerAppName
output containerAppId string = adapter.outputs.containerAppId
output containerAppInternalFqdn string = adapter.outputs.containerAppInternalFqdn
output inStubMode bool = adapter.outputs.inStubMode
