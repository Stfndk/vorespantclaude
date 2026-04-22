// ============================================================================
//  Vores Pant — Key Vault module  (COMP-015 / TASK-001)
// ----------------------------------------------------------------------------
//  One Key Vault per environment: kv-vorespant-{env}-we
//
//  Enforced by this module:
//    * Standard SKU (Premium only if HSM keys are needed — not today)
//    * Entra RBAC (access policies disabled — azure.md mandate)
//    * purge protection ON (cannot be turned off retroactively)
//    * soft-delete retention 90 days
//    * public network access Disabled — pulls via private endpoint only
//    * diagnostic settings to the environment's Log Analytics workspace
//      (AuditEvent + AzurePolicyEvaluationDetails + AllMetrics, 90d retention)
//
//  Secret naming convention (used by seed script + Container App module):
//    <service>-<purpose>[-primary|secondary]
//    e.g. Sql-ConnectionString, Jwt-SigningKey, Acs-Connection-Primary
// ============================================================================

@description('Azure region')
param location string

@description('Product short-name (e.g. "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Object id of the tenant the Key Vault belongs to')
param tenantId string = subscription().tenantId

@description('Log Analytics workspace resource id — target for diag settings')
param logAnalyticsWorkspaceId string = ''

@description('Tag block applied to the Key Vault')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Naming
// ----------------------------------------------------------------------------

var vaultName = 'kv-${product}-${environmentName}-we'

resource vault 'Microsoft.KeyVault/vaults@2024-04-01-preview' = {
  name: vaultName
  location: location
  tags: tags
  properties: {
    tenantId: tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enabledForDeployment: false
    enabledForTemplateDeployment: true
    enabledForDiskEncryption: false
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
    publicNetworkAccess: 'Disabled'
    networkAcls: {
      defaultAction: 'Deny'
      bypass: 'AzureServices'
      ipRules: []
      virtualNetworkRules: []
    }
  }
}

// ----------------------------------------------------------------------------
//  Diagnostic settings — audit events go to Log Analytics
// ----------------------------------------------------------------------------

resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = if (!empty(logAnalyticsWorkspaceId)) {
  name: 'diag-${vaultName}'
  scope: vault
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      {
        category: 'AuditEvent'
        enabled: true
        retentionPolicy: {
          enabled: true
          days: 90
        }
      }
      {
        category: 'AzurePolicyEvaluationDetails'
        enabled: true
        retentionPolicy: {
          enabled: true
          days: 90
        }
      }
    ]
    metrics: [
      {
        category: 'AllMetrics'
        enabled: true
        retentionPolicy: {
          enabled: true
          days: 30
        }
      }
    ]
  }
}

output vaultId string = vault.id
output vaultName string = vault.name
output vaultUri string = vault.properties.vaultUri
