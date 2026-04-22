// ============================================================================
//  Vores Pant — API Container App (staging) — COMP-005 / TASK-004
// ============================================================================

targetScope = 'resourceGroup'

@description('Image tag to deploy (short git SHA)')
param imageTag string
param containerAppsEnvironmentId string
param apiIdentityId string
param registryServer string
param keyVaultUri string

var product = 'vorespant'
var environmentName = 'staging'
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
    minReplicas: 2
    maxReplicas: 10
    scaleConcurrentRequests: 50
    cpu: '1.0'
    memory: '2Gi'
    extraEnvVars: [
      { name: 'GIT_SHA', value: imageTag }
    ]
  }
}

output apiInternalFqdn string = api.outputs.containerAppInternalFqdn
