// ============================================================================
//  Shared-scope resource locks  (COMP-017 / TASK-001)
// ----------------------------------------------------------------------------
//  Resource locks in Bicep must be declared against a strongly-typed target
//  resource. This module exists to hold the CanNotDelete lock on the shared
//  ACR (`crvorespantshared`) — keeping the main shared/main.bicep focused on
//  composition while this file carries the typed lock declaration.
// ============================================================================

@description('Name of the shared ACR resource (typically "crvorespantshared")')
param registryName string

resource registry 'Microsoft.ContainerRegistry/registries@2023-11-01-preview' existing = {
  name: registryName
}

resource acrLock 'Microsoft.Authorization/locks@2020-05-01' = {
  scope: registry
  name: '${registryName}-donotdelete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Shared container registry — deleting destroys every environment. See docs/devops/registry.md.'
  }
}

output lockId string = acrLock.id
