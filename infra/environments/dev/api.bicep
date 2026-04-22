// ============================================================================
//  Vores Pant — API Container App (dev)  — COMP-005 / TASK-004
// ----------------------------------------------------------------------------
//  Deploys vorespant-api-dev-we into the shared ACA environment, with KV
//  secret references, internal ingress (APIM only), and dev-sized scaling.
// ============================================================================

targetScope = 'resourceGroup'

@description('Image tag to deploy (short git SHA)')
param imageTag string

@description('Resource id of the shared ACA environment')
param containerAppsEnvironmentId string

@description('Resource id of the API user-assigned managed identity')
param apiIdentityId string

@description('Registry login server, e.g. crvorespantshared.azurecr.io')
param registryServer string

@description('Key Vault uri prefix for secret references')
param keyVaultUri string

var product = 'vorespant'
var environmentName = 'dev'
var serviceName = 'api'
var location = resourceGroup().location

module api '../../modules/container-app.bicep' = {
  name: 'api-${environmentName}'
  params: {
    location: location
    product: product
    environmentName: environmentName
    serviceName: serviceName
    containerAppsEnvironmentId: containerAppsEnvironmentId
    userAssignedIdentityId: apiIdentityId
    registryIdentityId: apiIdentityId
    registryServer: registryServer
    keyVaultUri: keyVaultUri
    image: '${registryServer}/${serviceName}:${imageTag}'
    targetPort: 8080
    ingressExposure: 'internal'
    minReplicas: 1
    maxReplicas: 3
    scaleConcurrentRequests: 50
    cpu: '0.5'
    memory: '1Gi'
    extraEnvVars: [
      { name: 'GIT_SHA', value: imageTag }
    ]
  }
}

output apiInternalFqdn string = api.outputs.containerAppInternalFqdn
