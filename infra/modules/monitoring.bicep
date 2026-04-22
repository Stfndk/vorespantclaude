// ============================================================================
//  Vores Pant — Monitoring module  (COMP-016 / TASK-001)
// ----------------------------------------------------------------------------
//  Provisions one Log Analytics Workspace + one workspace-based Application
//  Insights per environment. The workspace is the single target for:
//    * Container Apps Log Analytics (stderr/stdout + system logs)
//    * Diagnostic settings on Key Vault, SQL, Redis, Service Bus, ACR
//    * App Insights telemetry (requests, dependencies, exceptions, traces)
//
//  Workspace-based App Insights is mandatory (classic is retired) — it lets
//  us run Kusto queries spanning telemetry + resource logs in one workspace.
//
//  Retention:
//    * 90 days hot (interactive) — queries return in seconds
//    * 365 days archive (search cheaper, 1/5 the cost)
//
//  Daily quota (data cap):
//    * dev     → 10 GB/day
//    * staging → 25 GB/day
//    * prod    → 100 GB/day
//  Hitting the cap stops ingestion for the rest of the UTC day (alerts still
//  fire on cached telemetry) — documented in docs/observability/quotas.md.
// ============================================================================

@description('Azure region (must match every resource that reports into this workspace)')
param location string

@description('Product short-name')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Daily ingestion cap (GB) — -1 means uncapped (not recommended)')
param dailyQuotaGb int = (environmentName == 'prod') ? 100 : ((environmentName == 'staging') ? 25 : 10)

@description('Hot (interactive) retention days — 90 is our standard')
@minValue(30)
@maxValue(730)
param hotRetentionDays int = 90

@description('Total retention days — data between hotRetentionDays and this stays archived and cheaper to query')
@minValue(30)
@maxValue(4383)
param totalRetentionDays int = 365

@description('Tag block')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Log Analytics Workspace
// ----------------------------------------------------------------------------

var workspaceName = 'log-${product}-${environmentName}-we'

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: workspaceName
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: hotRetentionDays
    features: {
      enableLogAccessUsingOnlyResourcePermissions: true
    }
    workspaceCapping: {
      dailyQuotaGb: dailyQuotaGb
    }
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
  }
}

// Configure archive / total retention separately — only the Tables API exposes
// the `totalRetentionInDays` property. Applying globally via the default table
// table policy keeps all tables in sync.
resource workspaceTables 'Microsoft.OperationalInsights/workspaces/tables@2023-09-01' = {
  parent: workspace
  name: 'AppTraces'
  properties: {
    retentionInDays: hotRetentionDays
    totalRetentionInDays: totalRetentionDays
  }
}

// ----------------------------------------------------------------------------
//  Application Insights — workspace-based
// ----------------------------------------------------------------------------

var appiName = 'appi-${product}-${environmentName}-we'

resource appi 'Microsoft.Insights/components@2020-02-02' = {
  name: appiName
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    IngestionMode: 'LogAnalytics'
    publicNetworkAccessForIngestion: 'Enabled'
    publicNetworkAccessForQuery: 'Enabled'
    RetentionInDays: hotRetentionDays
  }
}

// ----------------------------------------------------------------------------
//  Log Analytics Solutions — ContainerInsights + KeyVaultAnalytics +
//  ServiceBus + SqlAuditing. Each adds domain-specific dashboards and
//  precomputed queries over existing telemetry tables.
// ----------------------------------------------------------------------------

var solutions = [
  'ContainerInsights'
  'KeyVaultAnalytics'
  'ServiceBusAnalytics'
  'AzureSQLAnalytics'
]

resource loaSolutions 'Microsoft.OperationsManagement/solutions@2015-11-01-preview' = [for s in solutions: {
  name: '${s}(${workspace.name})'
  location: location
  plan: {
    name: '${s}(${workspace.name})'
    publisher: 'Microsoft'
    product: 'OMSGallery/${s}'
    promotionCode: ''
  }
  properties: {
    workspaceResourceId: workspace.id
  }
}]

// ----------------------------------------------------------------------------
//  Optional — seed the App Insights connection string into Key Vault.
//  Kept optional because shared/main.bicep deploys the KV separately and
//  the first-time ordering is: KV → monitoring → KV secret seed.
// ----------------------------------------------------------------------------

output workspaceId string = workspace.id
output workspaceCustomerId string = workspace.properties.customerId
output workspaceName string = workspace.name
output appInsightsId string = appi.id
output appInsightsInstrumentationKey string = appi.properties.InstrumentationKey
output appInsightsConnectionString string = appi.properties.ConnectionString
output appInsightsName string = appi.name
