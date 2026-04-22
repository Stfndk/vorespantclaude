// ============================================================================
//  Reusable management-lock module — resource-group scope  (COMP-015 + 017)
// ----------------------------------------------------------------------------
//  When invoked with `scope: <resourceGroup>`, this module locks the RG
//  itself. For locking a specific resource inside an RG, use the inline
//  `Microsoft.Authorization/locks` extension-resource pattern directly in
//  the parent template — Bicep resource scoping is strongly typed, so a
//  generic wrapper cannot take arbitrary target types as a parameter.
//
//  Used for:
//    * rg-vorespant-prod — CanNotDelete (via prod/main.bicep with scope: rg)
//
//  Callers for per-resource locks (ACR, prod KV) compose the lock directly
//  against the resource symbol — see shared/main.bicep and prod/main.bicep
//  for the pattern.
// ============================================================================

@description('Friendly lock name — appears in the portal under the locked RG')
param lockName string

@description('Lock level — CanNotDelete blocks delete; ReadOnly blocks update + delete')
@allowed([ 'CanNotDelete', 'ReadOnly' ])
param lockLevel string = 'CanNotDelete'

@description('Human-readable explanation shown in the Azure portal')
param notes string = 'Protected by Vores Pant platform policy.'

resource lock 'Microsoft.Authorization/locks@2020-05-01' = {
  name: lockName
  properties: {
    level: lockLevel
    notes: notes
  }
}

output lockId string = lock.id
