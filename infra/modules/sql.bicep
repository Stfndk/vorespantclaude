// ============================================================================
//  Vores Pant — Azure SQL module  (COMP-009 / TASK-001)
// ----------------------------------------------------------------------------
//  One Azure SQL logical server + one database per environment:
//    sql-vorespant-{env}-we / vorespant
//
//  Per ADR-003 we use Azure SQL over PostgreSQL because the DRS Bilag 5 stack
//  is Dapper + SqlClient oriented. This module encodes every non-negotiable
//  from the architecture + security standards in one place:
//
//    * Entra-only auth (azureADOnlyAuthentication = true, no sql_login ever)
//    * AAD admin is an Entra group — continuity if a specific person leaves
//    * publicNetworkAccess Disabled — all traffic via private endpoint
//    * minimalTlsVersion 1.2, restrictOutboundNetworkAccess true
//    * TDE service-managed key (Enabled)
//    * SecurityAlertPolicy + VulnerabilityAssessment Enabled
//    * Auditing to the env Log Analytics Workspace (diag settings on DB)
//    * Short-term backup retention 35d; Long-term weekly 52w
//    * Geo-redundant backup on staging + prod, Local on dev
//    * Serverless auto-pause on dev/staging; GP_Gen5_4 zone-redundant on prod
//
//  Private endpoint wiring is gated on `subnetId` + `privateDnsZoneId` — until
//  COMP-005 (aca-environment) lands the VNet, the module still deploys and the
//  server sits correctly locked down (Disabled + no PE). The migrations ACA
//  Job can only reach it once COMP-005 and the PE are in place.
// ============================================================================

@description('Azure region')
param location string

@description('Product short-name (e.g. "vorespant")')
param product string = 'vorespant'

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Name of the database — always "vorespant" unless a second logical DB is ever needed')
param databaseName string = 'vorespant'

@description('Display name of the Entra group that acts as the SQL AD admin (e.g. "drs-vorespant-dev-sql-admin")')
param aadAdminGroupDisplayName string

@description('Object id of the Entra admin group (GUID)')
param aadAdminGroupObjectId string

@description('Tenant id for the AAD admin assignment — defaults to the subscription tenant')
param aadAdminTenantId string = subscription().tenantId

@description('Log Analytics workspace id — target for auditing + diag settings')
param logAnalyticsWorkspaceId string

@description('Subnet resource id for the Private Endpoint (empty = skip PE; VNet lands with COMP-005)')
param subnetId string = ''

@description('Private DNS zone id for privatelink.database.windows.net (required if subnetId is set)')
param privateDnsZoneId string = ''

@description('If true, applies a CanNotDelete lock on the database (prod default)')
param lockDatabase bool = false

@description('Tag block applied to all SQL resources in this module')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Per-env shape — distilled from architecture.json COMP-009 `config` block.
//  * prod: GP_Gen5_4 zone-redundant, geo-redundant backups, public access OFF
//  * staging: GP_S_Gen5_2 serverless, geo-redundant backups
//  * dev: GP_S_Gen5_2 serverless, local-redundant backups (cost-trim)
// ----------------------------------------------------------------------------

var isProd = environmentName == 'prod'
var isDev  = environmentName == 'dev'

var skuProd = {
  name: 'GP_Gen5_4'
  tier: 'GeneralPurpose'
  family: 'Gen5'
  capacity: 4
}

var skuServerless = {
  name: 'GP_S_Gen5_2'
  tier: 'GeneralPurpose'
  family: 'Gen5'
  capacity: 2
}

var databaseSku = isProd ? skuProd : skuServerless
var databaseMaxSizeBytes = isProd ? 137438953472 : 34359738368 // 128 GB prod, 32 GB non-prod

// Serverless-only properties. Bicep ignores these on GP_Gen5_4 but we keep
// them tidy by conditionally merging further down.
var autoPauseDelayMinutes = 60
var minCapacity = json('0.5')

var backupStorageRedundancy = isDev ? 'Local' : 'Geo'

var serverName = 'sql-${product}-${environmentName}-we'

// ----------------------------------------------------------------------------
//  Logical server
// ----------------------------------------------------------------------------

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: serverName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    // No SQL-auth admin. AAD-only means even administratorLogin is unusable.
    // The API still validates password complexity at parse time (min 8 chars,
    // upper + lower + digit + special), so we synthesise a deterministic
    // compliant placeholder via uniqueString(). Never usable at runtime.
    administratorLogin: 'saPlaceholder'
    administratorLoginPassword: 'A1!${uniqueString(serverName, environmentName, subscription().id)}Z9@'
    version: '12.0'
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Disabled'
    restrictOutboundNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      login: aadAdminGroupDisplayName
      principalType: 'Group'
      sid: aadAdminGroupObjectId
      tenantId: aadAdminTenantId
    }
  }
}

// Belt-and-braces: explicitly set the AAD-only enforcement as a child resource
// too. The API sometimes drops the flag when properties.administrators is
// updated separately — the child enforces it authoritatively.
resource aadOnlyAuth 'Microsoft.Sql/servers/azureADOnlyAuthentications@2023-08-01-preview' = {
  parent: sqlServer
  name: 'Default'
  properties: {
    azureADOnlyAuthentication: true
  }
}

// ----------------------------------------------------------------------------
//  Database
// ----------------------------------------------------------------------------

resource database 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  tags: tags
  sku: databaseSku
  properties: union(
    {
      collation: 'SQL_Latin1_General_CP1_CI_AS'
      maxSizeBytes: databaseMaxSizeBytes
      zoneRedundant: isProd
      requestedBackupStorageRedundancy: backupStorageRedundancy
      readScale: 'Disabled'
      isLedgerOn: false
      // Transparent Data Encryption is configured via a child resource below.
    },
    isProd ? {} : {
      autoPauseDelay: autoPauseDelayMinutes
      minCapacity: minCapacity
    }
  )
}

// ----------------------------------------------------------------------------
//  Transparent Data Encryption — service-managed key
// ----------------------------------------------------------------------------

resource tde 'Microsoft.Sql/servers/databases/transparentDataEncryption@2023-08-01-preview' = {
  parent: database
  name: 'current'
  properties: {
    state: 'Enabled'
  }
}

// ----------------------------------------------------------------------------
//  Backup retention — short-term + long-term
//  * STR: 35 days (max without LTR for Gen5 GP)
//  * LTR: keep a weekly backup for 52 weeks (one-year rolling window)
// ----------------------------------------------------------------------------

resource shortTermRetention 'Microsoft.Sql/servers/databases/backupShortTermRetentionPolicies@2023-08-01-preview' = {
  parent: database
  name: 'default'
  properties: {
    retentionDays: 35
    diffBackupIntervalInHours: 24
  }
}

resource longTermRetention 'Microsoft.Sql/servers/databases/backupLongTermRetentionPolicies@2023-08-01-preview' = {
  parent: database
  name: 'default'
  properties: {
    weeklyRetention: 'P52W'
    monthlyRetention: 'P0M'
    yearlyRetention: 'P0Y'
    weekOfYear: 1
  }
}

// ----------------------------------------------------------------------------
//  Threat protection (formerly Advanced Threat Protection) + auditing
// ----------------------------------------------------------------------------

resource securityAlertPolicy 'Microsoft.Sql/servers/securityAlertPolicies@2023-08-01-preview' = {
  parent: sqlServer
  name: 'Default'
  properties: {
    state: 'Enabled'
    emailAccountAdmins: true
    emailAddresses: [
      'platform@dansk-retursystem.dk'
    ]
    disabledAlerts: []
    retentionDays: 0
  }
}

// Server-level auditing → LAW. We enable both server and database scope so
// contained database events land in the same workspace.
resource serverAuditing 'Microsoft.Sql/servers/auditingSettings@2023-08-01-preview' = {
  parent: sqlServer
  name: 'default'
  properties: {
    state: 'Enabled'
    isAzureMonitorTargetEnabled: true
    auditActionsAndGroups: [
      'BATCH_COMPLETED_GROUP'
      'SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP'
      'FAILED_DATABASE_AUTHENTICATION_GROUP'
    ]
  }
}

// ----------------------------------------------------------------------------
//  Diagnostic settings — server-level (sends SQLSecurityAuditEvents + errors
//  to the env Log Analytics workspace). Metrics at the database scope below.
// ----------------------------------------------------------------------------

// Server-scope diag settings don't accept auditing categories — those attach
// to the master database instead. We still keep a server-scope settings
// resource for future categories (DevOpsOperationsAudit lands here when the
// management-plane API surface stabilises).

// Reference to the implicit `master` database. Server-level auditing with
// isAzureMonitorTargetEnabled=true requires SQLSecurityAuditEvents enabled on
// master's diag settings — otherwise the audit events never reach LAW.
resource masterDb 'Microsoft.Sql/servers/databases@2023-08-01-preview' existing = {
  parent: sqlServer
  name: 'master'
}

resource masterDiag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${serverName}-master'
  scope: masterDb
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'SQLSecurityAuditEvents', enabled: true, retentionPolicy: { enabled: true, days: 90 } }
    ]
  }
  dependsOn: [
    serverAuditing
  ]
}

resource dbDiag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${databaseName}'
  scope: database
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'SQLSecurityAuditEvents',        enabled: true,  retentionPolicy: { enabled: true, days: 90 } }
      { category: 'Errors',                        enabled: true,  retentionPolicy: { enabled: true, days: 90 } }
      { category: 'Timeouts',                      enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
      { category: 'Blocks',                        enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
      { category: 'Deadlocks',                     enabled: true,  retentionPolicy: { enabled: true, days: 90 } }
      { category: 'DatabaseWaitStatistics',        enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
      { category: 'QueryStoreRuntimeStatistics',   enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
      { category: 'QueryStoreWaitStatistics',      enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
      { category: 'AutomaticTuning',               enabled: true,  retentionPolicy: { enabled: true, days: 30 } }
    ]
    metrics: [
      { category: 'Basic',                   enabled: true, retentionPolicy: { enabled: true, days: 30 } }
      { category: 'InstanceAndAppAdvanced',  enabled: true, retentionPolicy: { enabled: true, days: 30 } }
      { category: 'WorkloadManagement',      enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
  }
  dependsOn: [
    serverAuditing
  ]
}

// ----------------------------------------------------------------------------
//  Vulnerability assessment — gated on a caller-supplied storage container.
//  Azure SQL requires storageContainerPath whenever recurringScans.isEnabled
//  is true, so until COMP-011 lands the audit Blob container we skip this
//  resource entirely. The caller can pass `vulnAssessmentStorageContainer` to
//  turn scans on (COMP-011 will populate it, emitting the full blob URL).
// ----------------------------------------------------------------------------

@description('Blob container URL (https://sa.blob.core.windows.net/container) for SQL vulnerability-assessment reports. Empty = skip until COMP-011.')
param vulnAssessmentStorageContainer string = ''

resource vulnAssessment 'Microsoft.Sql/servers/vulnerabilityAssessments@2023-08-01-preview' = if (!empty(vulnAssessmentStorageContainer)) {
  parent: sqlServer
  name: 'default'
  properties: {
    storageContainerPath: vulnAssessmentStorageContainer
    recurringScans: {
      isEnabled: true
      emailSubscriptionAdmins: true
      emails: [
        'platform@dansk-retursystem.dk'
      ]
    }
  }
  dependsOn: [
    securityAlertPolicy
  ]
}

// ----------------------------------------------------------------------------
//  Private endpoint — composed only when the caller passes a subnet + DNS zone
// ----------------------------------------------------------------------------

module privateEndpoint 'private-endpoint.bicep' = if (!empty(subnetId) && !empty(privateDnsZoneId)) {
  name: 'pe-${serverName}'
  params: {
    location: location
    name: 'pe-${serverName}'
    subnetId: subnetId
    targetResourceId: sqlServer.id
    groupId: 'sqlServer'
    privateDnsZoneId: privateDnsZoneId
    tags: tags
  }
}

// ----------------------------------------------------------------------------
//  Optional CanNotDelete lock — typically applied on prod via lockDatabase=true
// ----------------------------------------------------------------------------

resource dbLock 'Microsoft.Authorization/locks@2020-05-01' = if (lockDatabase) {
  scope: database
  name: '${serverName}-${databaseName}-donotdelete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Production Vores Pant database — deleting loses all live data. See docs/database/index.md.'
  }
}

// ----------------------------------------------------------------------------
//  Outputs — consumed by main.bicep to wire the DB CPU alert + KV secret seed
// ----------------------------------------------------------------------------

output sqlServerId string = sqlServer.id
output sqlServerName string = sqlServer.name
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output databaseId string = database.id
output deployedDatabaseName string = database.name
output serverPrincipalId string = sqlServer.identity.principalId
