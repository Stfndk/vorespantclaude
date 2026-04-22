// ============================================================================
//  Vores Pant — DIS Adapter Container App (prod)  — COMP-007 / TASK-003
// ----------------------------------------------------------------------------
//  Deploys vorespant-dis-adapter-prod-we into the shared ACA environment.
//  Internal ingress only.
//
//  Prod posture:
//    * min 2 / max 8 — two always-warm replicas avoid any cold-start on the
//      token cache and give single-replica-loss tolerance (the API is allowed
//      to retry, but a zero-replica blip is still measurable in p95). Max 8
//      lets us absorb the Monday-morning floor-staff burst across ~2 000
//      stores without scale lag.
//    * 0.5 CPU / 1 Gi matches the dev/staging sizing — Polly + HttpClient
//      have very low per-replica overhead; we scale wide, not tall.
//    * DIS base URL and token endpoint point at the production DIS facade.
//      ClientId + ClientSecretName are seeded by DRS ops per the rotation
//      runbook (docs/security/secrets-inventory.md). Stub mode is NOT
//      expected in production; the deployment will refuse to roll out with a
//      blank base URL.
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

@description('Upstream DIS facade base URL. Defaults to the production DIS endpoint.')
param disBaseUrl string = 'https://dis.dansk-retursystem.dk'

@description('DIS OAuth2 token endpoint.')
param disTokenUrl string = 'https://dis.dansk-retursystem.dk/oauth2/token'

@description('DIS OAuth2 client id (override via pipeline var when rotated).')
param disClientId string = ''

@description('DIS OAuth2 scope. Defaults to api://dis/.default.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name for the DIS OAuth2 client secret.')
param disClientSecretName string = 'Dis-ClientSecret-Primary'

var product = 'vorespant'
var environmentName = 'prod'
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
    minReplicas: 2
    maxReplicas: 8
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
