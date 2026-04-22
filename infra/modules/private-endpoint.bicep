// ============================================================================
//  Reusable private endpoint module  (COMP-015 + COMP-017)
// ----------------------------------------------------------------------------
//  Creates a private endpoint bound to a specific subnet + target resource,
//  then wires the endpoint's NIC into a Private DNS Zone group so service
//  FQDN resolution stays inside the VNet.
//
//  Used by:
//    * Key Vault per env → privatelink.vaultcore.azure.net
//    * ACR (shared)     → privatelink.azurecr.io (linked to all three VNets)
//
//  The caller owns the Private DNS Zone + VNet links — this module just
//  attaches the endpoint to an existing zone id.
// ============================================================================

@description('Azure region (must match the subnet region)')
param location string

@description('Friendly name for the private endpoint resource')
param name string

@description('Resource id of the existing subnet (must have privateEndpointNetworkPolicies disabled)')
param subnetId string

@description('Resource id of the target service (e.g. ACR id, Key Vault id)')
param targetResourceId string

@description('Sub-resource name on the target — "registry" for ACR, "vault" for KV')
param groupId string

@description('Resource id of the Private DNS Zone for the service (e.g. privatelink.azurecr.io)')
param privateDnsZoneId string

@description('Tag block')
param tags object = {}

resource endpoint 'Microsoft.Network/privateEndpoints@2023-11-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    subnet: {
      id: subnetId
    }
    privateLinkServiceConnections: [
      {
        name: '${name}-link'
        properties: {
          privateLinkServiceId: targetResourceId
          groupIds: [ groupId ]
        }
      }
    ]
  }
}

resource zoneGroup 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2023-11-01' = {
  name: 'default'
  parent: endpoint
  properties: {
    privateDnsZoneConfigs: [
      {
        name: replace(replace(last(split(privateDnsZoneId, '/')), '.', '-'), 'privatelink-', 'pl-')
        properties: {
          privateDnsZoneId: privateDnsZoneId
        }
      }
    ]
  }
}

output endpointId string = endpoint.id
output endpointName string = endpoint.name
