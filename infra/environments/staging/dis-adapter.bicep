// ============================================================================
//  Vores Pant — DIS Adapter Container App (staging)  — COMP-007 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-dis-adapter-staging-we into the shared ACA environment.
//  Internal ingress only.
//
//  Staging posture:
//    * min 1 / max 4 — enough headroom for UAT traffic + the nightly full-
//      catalogue refresh. The token cache stays warm on the single min replica.
//    * DIS config is seeded — staging points at the DIS sandbox facade handed
//      over by DRS ops. Client secret lives at kv-vorespant-staging-we with
//      name `Dis-ClientSecret-Primary` (matches seed-keyvault.sh catalogue).
//    * Real HTTP is therefore live in staging: circuit breakers, retries,
//      audit logs and the OTel counters all exercise their production code
//      paths on every call.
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

@description('Upstream DIS facade base URL. Defaults to the staging-sandbox DIS endpoint.')
param disBaseUrl string = 'https://dis-sandbox.dansk-retursystem.dk'

@description('DIS OAuth2 token endpoint.')
param disTokenUrl string = 'https://dis-sandbox.dansk-retursystem.dk/oauth2/token'

@description('DIS OAuth2 client id (override via pipeline var when rotated).')
param disClientId string = ''

@description('DIS OAuth2 scope. Defaults to api://dis/.default.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name for the DIS OAuth2 client secret. Empty = stub mode.')
param disClientSecretName string = 'Dis-ClientSecret-Primary'

var product = 'vorespant'
var environmentName = 'staging'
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
    maxReplicas: 4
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
