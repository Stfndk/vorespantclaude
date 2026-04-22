// ============================================================================
//  Shared Private DNS Zone + VNet links  (COMP-017 / TASK-001)
// ----------------------------------------------------------------------------
//  Creates a single privatelink zone (e.g. privatelink.azurecr.io) in the
//  shared RG and links it to every spoke VNet so services in dev, staging,
//  and prod can all resolve the shared endpoint to its VNet-scoped IP.
//
//  One zone per Azure service (ACR, KV, SQL, Redis, Service Bus, Blob).
//  Key Vault zones are per-env so each env resolves to its own KV IP — this
//  module is used specifically for cross-env zones where all envs resolve to
//  the same shared resource.
// ============================================================================

@description('Private DNS zone name (e.g. privatelink.azurecr.io)')
param zoneName string

@description('VNet resource ids to link to the zone (typically the three spoke VNets)')
param linkedVnetIds array

resource zone 'Microsoft.Network/privateDnsZones@2024-06-01' = {
  name: zoneName
  location: 'global'
}

resource vnetLinks 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2024-06-01' = [for (vnetId, i) in linkedVnetIds: {
  name: 'link-${i}-${uniqueString(vnetId)}'
  parent: zone
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: {
      id: vnetId
    }
  }
}]

output zoneId string = zone.id
output zoneName string = zone.name
