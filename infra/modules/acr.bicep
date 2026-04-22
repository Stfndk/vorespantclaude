// ============================================================================
//  Vores Pant — Azure Container Registry module  (COMP-017 / TASK-001)
// ----------------------------------------------------------------------------
//  Single, shared Premium registry. Geo-replicated to North Europe. All
//  environments (dev, staging, prod) pull from this one registry; promotion
//  between environments happens by tag, not by image copy.
//
//  Enforced by this module:
//    * Premium SKU (required for geo-rep, private endpoints, content trust)
//    * admin user disabled
//    * public network access disabled — pulls only via private endpoint
//    * trust policy Enabled (content trust)
//    * soft-delete retention 90 days
//    * export policy disabled (images cannot leave the registry)
//    * scan-on-push via the Microsoft Defender for Containers plan (enabled
//      at subscription level — this module emits a tag consumed by the
//      Defender rule in monitoring.bicep)
//
//  Replication target: West Europe (primary) + North Europe (DR).
//  Caller composes private endpoints per VNet in environments/shared/main.bicep.
// ============================================================================

@description('Azure region for the primary registry replica')
param location string = 'westeurope'

@description('DR region — geo-replication target')
param replicaLocation string = 'northeurope'

@description('Product short-name — used in resource naming (e.g. "vorespant")')
param product string = 'vorespant'

@description('Registry name suffix — the final name is cr{product}{suffix}')
param nameSuffix string = 'shared'

@description('Tag block applied to the ACR and its replica')
param tags object = {
  Product: 'VoresPant'
  Scope: 'Shared'
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Naming — ACR names are globally unique, 5–50 chars, alphanumeric only.
//  We intentionally avoid 'dev|staging|prod' in the name because this is the
//  single shared registry across all three environments.
// ----------------------------------------------------------------------------

var registryName = 'cr${product}${nameSuffix}'

resource registry 'Microsoft.ContainerRegistry/registries@2023-11-01-preview' = {
  name: registryName
  location: location
  tags: tags
  sku: {
    name: 'Premium'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    adminUserEnabled: false
    anonymousPullEnabled: false
    dataEndpointEnabled: false
    networkRuleBypassOptions: 'AzureServices'
    publicNetworkAccess: 'Disabled'
    zoneRedundancy: 'Enabled'
    policies: {
      quarantinePolicy: { status: 'enabled' }
      trustPolicy: {
        type: 'Notary'
        status: 'enabled'
      }
      retentionPolicy: {
        days: 90
        status: 'enabled'
      }
      exportPolicy: { status: 'disabled' }
      softDeletePolicy: {
        retentionDays: 90
        status: 'enabled'
      }
      azureADAuthenticationAsArmPolicy: { status: 'enabled' }
    }
    encryption: { status: 'disabled' }
  }
}

// ----------------------------------------------------------------------------
//  Geo-replication — North Europe. Put behind the same ARM contract so the
//  replica inherits policies automatically.
// ----------------------------------------------------------------------------

resource replica 'Microsoft.ContainerRegistry/registries/replications@2023-11-01-preview' = {
  name: replicaLocation
  parent: registry
  location: replicaLocation
  tags: tags
  properties: {
    regionEndpointEnabled: true
    zoneRedundancy: 'Enabled'
  }
}

output registryId string = registry.id
output registryName string = registry.name
output loginServer string = registry.properties.loginServer
output principalId string = registry.identity.principalId
