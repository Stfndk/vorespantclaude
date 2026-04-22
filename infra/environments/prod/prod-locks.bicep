// ============================================================================
//  Prod-environment resource locks  (COMP-015 / TASK-001)
// ----------------------------------------------------------------------------
//  Locks the production Key Vault with CanNotDelete. Placed in a dedicated
//  module so the typed `scope: vault` pattern stays close to the referenced
//  resource.
// ============================================================================

@description('Name of the production Key Vault (typically "kv-vorespant-prod-we")')
param vaultName string

resource vault 'Microsoft.KeyVault/vaults@2024-04-01-preview' existing = {
  name: vaultName
}

resource kvLock 'Microsoft.Authorization/locks@2020-05-01' = {
  scope: vault
  name: '${vaultName}-donotdelete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Production Key Vault — removal cascades into every Container App refusing to start. See docs/devops/secrets.md.'
  }
}

output lockId string = kvLock.id
