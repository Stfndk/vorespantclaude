// ============================================================================
//  Reusable role-assignment module  (COMP-017 / TASK-001 — supports all RBAC)
// ----------------------------------------------------------------------------
//  Deterministic GUIDs mean re-deploying the same (principal, role, scope)
//  tuple is a no-op. Used for:
//    * AcrPull → each Container App user-assigned identity
//    * AcrPush → the three GitHub Workload-Identity App Registrations
//    * Key Vault Secrets Officer → GitHub pipeline principals
//    * Key Vault Secrets User → each Container App user-assigned identity
// ============================================================================

@description('Scope resource id — e.g. the ACR or Key Vault resource id')
param scopeResourceId string

@description('Principal (object) id to grant the role to')
param principalId string

@description('Principal type — ServicePrincipal for MIs and App Regs, User for humans')
@allowed([ 'ServicePrincipal', 'User', 'Group' ])
param principalType string = 'ServicePrincipal'

@description('Role definition id — full path, e.g. /subscriptions/xxxx/providers/Microsoft.Authorization/roleDefinitions/<guid>')
param roleDefinitionId string

@description('Friendly label — embedded in the deterministic name so re-runs are idempotent')
param roleName string

// ----------------------------------------------------------------------------
//  Deterministic name — same inputs always produce the same GUID, so the
//  assignment is created once and patched on subsequent deployments.
// ----------------------------------------------------------------------------

var assignmentName = guid(scopeResourceId, principalId, roleDefinitionId, roleName)

resource assignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: assignmentName
  properties: {
    principalId: principalId
    principalType: principalType
    roleDefinitionId: roleDefinitionId
    description: 'Granted by Bicep: ${roleName}'
  }
}

output assignmentId string = assignment.id
