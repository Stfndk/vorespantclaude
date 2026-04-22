// Vores Pant — dev environment entry point
// Subscription-scoped deployment; provisions a single resource group and wires
// the shared modules into it.

targetScope = 'subscription'

@description('Short git SHA of the image to deploy')
param image_tag string = 'local'

@description('Azure region for the primary environment')
param location string = 'westeurope'

@description('Environment name — used in every resource name')
param environment string = 'dev'

@description('Object id of the github-vorespant-dev Workload Identity App Registration')
param githubWifPrincipalId string = ''

@description('Object ids of the user-assigned Managed Identities for each Container App in this env')
param containerAppPrincipalIds array = []

@description('Container App resource ids — restart-count alerts deploy one per id')
param containerAppIds array = []

@description('Display name of the Entra group that acts as the SQL AD admin in dev')
param sqlAadAdminGroupDisplayName string = 'drs-vorespant-dev-sql-admin'

@description('Object id (GUID) of the Entra group used as the SQL AD admin in dev')
param sqlAadAdminGroupObjectId string = ''

@description('Public hostname for the availability test (empty = skip — dev has no ingress yet)')
param publicHealthHost string = ''

@description('Flip to true once KV secrets Teams-Webhook-Alerts + PagerDuty-RoutingKey-Platform have been seeded')
param deployAlerts bool = false

@description('Flip to true once ACA has deployed and the backend FQDN is known. Provisions APIM + WAF.')
param deployEdge bool = false

@description('Backend API internal FQDN (ACA) — e.g. ca-api-vorespant-dev.internal.<region>.azurecontainerapps.io. Required when deployEdge is true.')
param backendApiFqdn string = ''

@description('MSAL client id for the dev workforce-tenant App Registration. Override via pipeline var.')
param msalClientIdWeb string = '00000000-0000-0000-0000-000000000000'

@description('Sentry DSN for vorespant-web-dev (optional).')
param sentryDsnWeb string = ''

@description('Override to pin a specific web hostname into AFD — leave empty to use the SWA-assigned default hostname.')
param webHostnameOverride string = ''

// ---------------------------------------------------------------------------
//  Notifications worker (COMP-006 TASK-003) — flipped once COMP-005 has
//  provisioned the ACA environment + the worker MI, and COMP-006 TASK-001/002
//  images have been pushed to ACR. In dev the worker runs with FCM + ACS in
//  stub mode (no secrets seeded) — every would-have-sent envelope is logged
//  to Application Insights for visual review.
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the worker MI, and the worker image has been pushed to ACR.')
param deployNotificationsWorker bool = false

@description('Resource id of the shared ACA environment. Required when deployNotificationsWorker is true.')
param containerAppsEnvironmentId string = ''

@description('Resource id of the notifications-worker user-assigned managed identity. Required when deployNotificationsWorker is true.')
param notificationsWorkerIdentityId string = ''

@description('Registry login server, e.g. crvorespantshared.azurecr.io. Required when deployNotificationsWorker is true.')
param notificationsRegistryServer string = ''

@description('Key Vault secret name for FCM credentials JSON. Empty = push channel stays in stub mode (dev default).')
param fcmCredentialsSecretName string = ''

@description('Key Vault secret name for ACS connection string. Empty = email+SMS stay in stub mode (dev default).')
param acsConnectionSecretName string = ''

// ---------------------------------------------------------------------------
//  DIS adapter (COMP-007 TASK-003) — flipped once COMP-005 has provisioned
//  the ACA environment + the dis-adapter MI, and COMP-007 TASK-001/002 images
//  have been pushed to ACR. In dev the adapter runs in stub mode (no DIS
//  config seeded) — the four upstream facades return canned DTOs, and the
//  Polly pipelines stay idle. Real HTTP is lit up in staging + prod.
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the dis-adapter MI, and the dis-adapter image has been pushed to ACR.')
param deployDisAdapter bool = false

@description('Resource id of the dis-adapter user-assigned managed identity. Required when deployDisAdapter is true.')
param disAdapterIdentityId string = ''

@description('Registry login server for the dis-adapter image, e.g. crvorespantshared.azurecr.io. Required when deployDisAdapter is true.')
param disAdapterRegistryServer string = ''

@description('Upstream DIS facade base URL. Empty = stub mode (dev default — no real DIS sandbox for dev yet).')
param disBaseUrl string = ''

@description('DIS OAuth2 token endpoint. Empty = stub mode.')
param disTokenUrl string = ''

@description('DIS OAuth2 client id. Empty = stub mode.')
param disClientId string = ''

@description('DIS OAuth2 scope.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name for the DIS OAuth2 client secret. Empty = stub mode (dev default).')
param disClientSecretName string = ''

// ---------------------------------------------------------------------------
//  Scheduled jobs (COMP-008 TASK-002) — flipped once COMP-005 has landed the
//  ACA environment + the jobs MI, and the vorespant-jobs image has been
//  pushed to ACR. In dev the DIS adapter base URL is typically empty, so the
//  master-data-sync and dis-drift-check jobs log `[stub]` and exit 0. Once
//  deployDisAdapter goes true above, pass disAdapter.outputs.containerAppInternalFqdn
//  through as jobsDisBaseUrl so the jobs talk to the same adapter the API does.
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the jobs MI, and the vorespant-jobs image has been pushed to ACR.')
param deployJobs bool = false

@description('Resource id of the jobs user-assigned managed identity. Required when deployJobs is true.')
param jobsIdentityId string = ''

@description('Registry login server for the jobs image, e.g. crvorespantshared.azurecr.io. Required when deployJobs is true.')
param jobsRegistryServer string = ''

@description('DIS adapter internal FQDN (https://...) threaded into master-data-sync + dis-drift-check. Empty = jobs stay in stub mode.')
param jobsDisBaseUrl string = ''

var product = 'vorespant'

// ---------------------------------------------------------------------------
//  Resource group
// ---------------------------------------------------------------------------

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${product}-${environment}'
  location: location
  tags: {
    Product: 'VoresPant'
    Environment: environment
    Owner: 'stp@dansk-retursystem.dk'
    CostCenter: 'DRS-IT'
  }
}

// ---------------------------------------------------------------------------
//  Monitoring — Log Analytics Workspace + App Insights (provisioned first so
//  every downstream module can wire its diagnostic settings into the workspace)
// ---------------------------------------------------------------------------

module monitoring '../../modules/monitoring.bicep' = {
  scope: rg
  name: 'monitoring'
  params: {
    location: location
    product: product
    environmentName: environment
  }
}

// ---------------------------------------------------------------------------
//  Key Vault — one per env, Entra RBAC, purge protection, private endpoint
// ---------------------------------------------------------------------------

module keyvault '../../modules/keyvault.bicep' = {
  scope: rg
  name: 'keyvault'
  params: {
    location: location
    product: product
    environmentName: environment
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
  }
}

// Role definitions
// - Key Vault Secrets Officer: b86a8fe4-44ce-4948-aee5-eccb2c155cd7
// - Key Vault Secrets User:    4633458b-17de-408a-b874-0445c86b69e6
var secretsOfficerRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7')
var secretsUserRoleId    = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')

module kvRbacPipeline '../../modules/role-assignment.bicep' = if (!empty(githubWifPrincipalId)) {
  scope: rg
  name: 'kv-rbac-pipeline'
  params: {
    scopeResourceId: keyvault.outputs.vaultId
    principalId: githubWifPrincipalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: secretsOfficerRoleId
    roleName: 'KeyVaultSecretsOfficer-github-${environment}'
  }
}

module kvRbacApps '../../modules/role-assignment.bicep' = [for (mi, i) in containerAppPrincipalIds: {
  scope: rg
  name: 'kv-rbac-app-${i}'
  params: {
    scopeResourceId: keyvault.outputs.vaultId
    principalId: mi
    principalType: 'ServicePrincipal'
    roleDefinitionId: secretsUserRoleId
    roleName: 'KeyVaultSecretsUser-app-${i}'
  }
}]

// ---------------------------------------------------------------------------
//  Workbooks — always deploy (no secret deps)
// ---------------------------------------------------------------------------

module workbooks '../../modules/workbooks.bicep' = {
  scope: rg
  name: 'workbooks'
  params: {
    location: location
    product: product
    environmentName: environment
    workspaceId: monitoring.outputs.workspaceId
    appInsightsId: monitoring.outputs.appInsightsId
  }
}

// ---------------------------------------------------------------------------
//  Alerts — gated by deployAlerts flag. Requires KV secrets Teams-Webhook-Alerts
//  + PagerDuty-RoutingKey-Platform to exist at deployment time. See
//  docs/observability/alert-catalog.md for the onboarding order.
// ---------------------------------------------------------------------------

// Existing reference to the vault we just created — used by modules that need
// to pass secrets via `getSecret()` (Bicep resolves the reference at deploy
// time, never inlining the raw value into the template).
resource kvRef 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  scope: rg
  name: keyvault.outputs.vaultName
}

module alerts '../../modules/alerts.bicep' = if (deployAlerts) {
  scope: rg
  name: 'alerts'
  params: {
    location: location
    product: product
    environmentName: environment
    workspaceId: monitoring.outputs.workspaceId
    appInsightsId: monitoring.outputs.appInsightsId
    containerAppIds: containerAppIds
    // alerts.bicep's "sqlServerId" param actually scopes on the database for
    // Azure SQL (metric cpu_percent lives on microsoft.sql/servers/databases),
    // so we pass the database resource id here, not the server id.
    sqlServerId: sql.outputs.databaseId
    serviceBusNamespaceId: servicebus.outputs.namespaceId
    publicHealthHost: publicHealthHost
    teamsWebhookUrl: kvRef.getSecret('Teams-Webhook-Alerts')
    pagerDutyRoutingKey: kvRef.getSecret('PagerDuty-RoutingKey-Platform')
  }
}

// ---------------------------------------------------------------------------
//  Azure SQL — sql-vorespant-dev-we / vorespant. Serverless, no PE yet (VNet
//  lands with COMP-005). publicNetworkAccess is Disabled, so until the PE is
//  wired the DB is only reachable from inside-Azure AAD-authed tooling that
//  runs against the server FQDN — no SQL-auth anywhere.
// ---------------------------------------------------------------------------

module sql '../../modules/sql.bicep' = {
  scope: rg
  name: 'sql'
  params: {
    location: location
    product: product
    environmentName: environment
    aadAdminGroupDisplayName: sqlAadAdminGroupDisplayName
    aadAdminGroupObjectId: sqlAadAdminGroupObjectId
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    // subnetId + privateDnsZoneId left empty until COMP-005 (aca-environment)
    // creates the VNet + privatelink.database.windows.net private DNS zone.
    subnetId: ''
    privateDnsZoneId: ''
    lockDatabase: false
  }
}

// ---------------------------------------------------------------------------
//  Redis cache — redis-vorespant-dev-we. Basic C0 single-node (no SLA, cheapest).
//  publicNetworkAccess Disabled, PE wiring deferred until COMP-005 lands the
//  VNet + privatelink.redis.cache.windows.net zone. Consumers (API, dis-adapter)
//  connect via StackExchange.Redis using DefaultAzureCredential once the PE is
//  in place.
// ---------------------------------------------------------------------------

module redis '../../modules/redis.bicep' = {
  scope: rg
  name: 'redis'
  params: {
    location: location
    product: product
    environmentName: environment
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    subnetId: ''
    privateDnsZoneId: ''
  }
}

// ---------------------------------------------------------------------------
//  Storage — st-vorespant-dev-we<hash>. LRS single-region (dev is expendable).
//  allowSharedKeyAccess=false (Entra auth only), publicNetworkAccess Disabled,
//  PE deferred until COMP-005 VNet lands. Four containers (videos, attachments,
//  exports, audit-archive) with lifecycle rules and soft-delete 14d.
// ---------------------------------------------------------------------------

module storage '../../modules/storage.bicep' = {
  scope: rg
  name: 'storage'
  params: {
    location: location
    product: product
    environmentName: environment
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    subnetId: ''
    privateDnsZoneId: ''
    capacityAlertActionGroupId: ''
  }
}

// ---------------------------------------------------------------------------
//  Service Bus — sb-vorespant-dev-we. Standard tier, four topics with
//  duplicate-detection (10m window) + TTL 14d, subscriptions per consumer.
//  disableLocalAuth=true — MI only, enforced by RBAC wired with ACA (COMP-005).
// ---------------------------------------------------------------------------

module servicebus '../../modules/servicebus.bicep' = {
  scope: rg
  name: 'servicebus'
  params: {
    location: location
    product: product
    environmentName: environment
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    subnetId: ''
    privateDnsZoneId: ''
    dlqAlertActionGroupId: ''
  }
}

// ---------------------------------------------------------------------------
//  Front Door WAF policy — one per env. Deployed at 'global' scope; sits in
//  the same RG as the rest of the stack for RBAC and cost attribution.
//  Dev runs in Detection mode (log-only) while we tune exclusions.
// ---------------------------------------------------------------------------

module waf '../../modules/frontdoor-waf.bicep' = if (deployEdge) {
  scope: rg
  name: 'waf'
  params: {
    environmentName: environment
  }
}

// ---------------------------------------------------------------------------
//  API Management — public access disabled, ingress via AFD Private Link only.
//  In dev the subnetId is empty (no VNet yet), so APIM uses StandardV2 + the
//  default networking; once COMP-005 lands the ACA VNet we'll re-run with a
//  dedicated APIM subnet.
// ---------------------------------------------------------------------------

module apim '../../modules/apim.bicep' = if (deployEdge) {
  scope: rg
  name: 'apim'
  params: {
    location: location
    environmentName: environment
    keyVaultName: keyvault.outputs.vaultName
    appInsightsId: monitoring.outputs.appInsightsId
    appInsightsInstrumentationKey: monitoring.outputs.appInsightsInstrumentationKey
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    backendApiFqdn: backendApiFqdn
    subnetId: ''
  }
}

// ---------------------------------------------------------------------------
//  Web portal (Static Web Apps) — COMP-002 TASK-008
//  SWA Standard tier; AFD terminates the public URL and the SWA sits behind
//  it. Must be deployed before the Front Door module so we can feed the
//  SWA's defaultHostname into AFD's `webHostname` origin binding.
// ---------------------------------------------------------------------------

module web './web.bicep' = {
  scope: rg
  name: 'web'
  params: {
    location: location
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    apiBaseUrl: '' // dev AFD endpoint populated after deployEdge=true run
    msalClientId: msalClientIdWeb
    sentryDsn: sentryDsnWeb
  }
}

module frontdoor '../../modules/frontdoor.bicep' = if (deployEdge) {
  scope: rg
  name: 'frontdoor'
  params: {
    environmentName: environment
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    wafPolicyId: waf.outputs.wafPolicyId
    apimHostname: apim.outputs.apimHostname
    webHostname: empty(webHostnameOverride) ? web.outputs.defaultHostname : webHostnameOverride
    apimPrivateLinkResourceId: apim.outputs.apimId
  }
}

// --- Module placeholders — populated in subsequent M1 components ---
// module aca        'aca.bicep'          = { scope: rg, name: 'aca'          params: {...} }

// ---------------------------------------------------------------------------
//  Notifications worker Container App — COMP-006 TASK-003
//  Headless, queue-driven. No HTTP ingress. KEDA scale rule against the
//  `notifications` topic's `notifications-worker` subscription (the Service
//  Bus topology was laid down in TASK-001 via modules/servicebus.bicep).
//  The worker MI must already be present in containerAppPrincipalIds so the
//  role-assignment loop above grants it Key Vault Secrets User — otherwise
//  secret refs resolve to 403 at container start.
// ---------------------------------------------------------------------------

module notificationsWorker './notifications-worker.bicep' = if (deployNotificationsWorker) {
  scope: rg
  name: 'notifications-worker'
  params: {
    imageTag: image_tag
    containerAppsEnvironmentId: containerAppsEnvironmentId
    workerIdentityId: notificationsWorkerIdentityId
    registryServer: notificationsRegistryServer
    keyVaultUri: keyvault.outputs.vaultUri
    fcmCredentialsSecretName: fcmCredentialsSecretName
    acsConnectionSecretName: acsConnectionSecretName
  }
}

// ---------------------------------------------------------------------------
//  DIS adapter Container App — COMP-007 TASK-003
//  Internal-ingress Container App wrapping the four DIS upstream facades
//  (Navision, Tomra, Zylinc, CRM). The adapter MI must already be present in
//  containerAppPrincipalIds so the role-assignment loop above grants it Key
//  Vault Secrets User — otherwise SQL / Sentry / AppInsights / Dis-ClientSecret
//  refs resolve to 403 at container start.
// ---------------------------------------------------------------------------

module disAdapter './dis-adapter.bicep' = if (deployDisAdapter) {
  scope: rg
  name: 'dis-adapter'
  params: {
    imageTag: image_tag
    containerAppsEnvironmentId: containerAppsEnvironmentId
    disAdapterIdentityId: disAdapterIdentityId
    registryServer: disAdapterRegistryServer
    keyVaultUri: keyvault.outputs.vaultUri
    disBaseUrl: disBaseUrl
    disTokenUrl: disTokenUrl
    disClientId: disClientId
    disScope: disScope
    disClientSecretName: disClientSecretName
  }
}

// ---------------------------------------------------------------------------
//  Scheduled Jobs — COMP-008 TASK-002
//  Five ACA Jobs: four scheduled (master-data-sync, kpi-aggregate,
//  retention-sweep, dis-drift-check) + one manual (dlq-drain). All run under
//  the same jobs MI, which must be present in containerAppPrincipalIds so the
//  KV role-assignment loop above grants it Secrets User.
// ---------------------------------------------------------------------------

module jobs './jobs.bicep' = if (deployJobs) {
  scope: rg
  name: 'jobs'
  params: {
    imageTag: image_tag
    containerAppsEnvironmentId: containerAppsEnvironmentId
    jobsIdentityId: jobsIdentityId
    registryServer: jobsRegistryServer
    keyVaultUri: keyvault.outputs.vaultUri
    disAdapterBaseUrl: jobsDisBaseUrl
  }
}

output resourceGroupName string = rg.name
output environmentName string = environment
output imageTag string = image_tag
output keyVaultId string = keyvault.outputs.vaultId
output keyVaultUri string = keyvault.outputs.vaultUri
output logAnalyticsWorkspaceId string = monitoring.outputs.workspaceId
output logAnalyticsWorkspaceName string = monitoring.outputs.workspaceName
output appInsightsId string = monitoring.outputs.appInsightsId
output appInsightsName string = monitoring.outputs.appInsightsName
output sqlServerId string = sql.outputs.sqlServerId
output sqlServerFqdn string = sql.outputs.sqlServerFqdn
output sqlDatabaseId string = sql.outputs.databaseId
output sqlDatabaseName string = sql.outputs.deployedDatabaseName
output redisId string = redis.outputs.redisId
output redisName string = redis.outputs.redisName
output redisHost string = redis.outputs.redisHost
output storageAccountId string = storage.outputs.storageAccountId
output storageAccountName string = storage.outputs.storageAccountName
output storagePrimaryBlobEndpoint string = storage.outputs.storagePrimaryBlobEndpoint
output serviceBusNamespaceId string = servicebus.outputs.namespaceId
output serviceBusNamespaceName string = servicebus.outputs.namespaceName
output serviceBusNamespaceFqdn string = servicebus.outputs.namespaceFqdn
// App Insights connection string is sensitive — emitted so the deploy pipeline
// can seed it into Key Vault as `ApplicationInsights-ConnectionString` via
// `infra/scripts/seed-keyvault.sh`. Never log this output.
@secure()
output appInsightsConnectionString string = monitoring.outputs.appInsightsConnectionString
output wafPolicyId string = deployEdge ? waf.outputs.wafPolicyId : ''
output apimId string = deployEdge ? apim.outputs.apimId : ''
output apimHostname string = deployEdge ? apim.outputs.apimHostname : ''
output apimPrincipalId string = deployEdge ? apim.outputs.apimPrincipalId : ''
output frontDoorProfileId string = deployEdge ? frontdoor.outputs.profileId : ''
output frontDoorApiHostname string = deployEdge ? frontdoor.outputs.apiEndpointHostname : ''
output frontDoorAppHostname string = deployEdge ? frontdoor.outputs.appEndpointHostname : ''
output notificationsWorkerContainerAppName string = deployNotificationsWorker ? notificationsWorker.outputs.containerAppName : ''
output notificationsWorkerContainerAppId string = deployNotificationsWorker ? notificationsWorker.outputs.containerAppId : ''
output disAdapterContainerAppName string = deployDisAdapter ? disAdapter.outputs.containerAppName : ''
output disAdapterContainerAppId string = deployDisAdapter ? disAdapter.outputs.containerAppId : ''
output disAdapterInternalFqdn string = deployDisAdapter ? disAdapter.outputs.containerAppInternalFqdn : ''
output disAdapterInStubMode bool = deployDisAdapter ? disAdapter.outputs.inStubMode : true
output webStaticWebAppId string = web.outputs.staticWebAppId
output webStaticWebAppName string = web.outputs.staticWebAppName
output webDefaultHostname string = web.outputs.defaultHostname
output webPrincipalId string = web.outputs.principalId
output jobsDeployed bool = deployJobs
output jobsJobNames array = deployJobs ? jobs.outputs.jobNames : []
output jobsMasterDataSyncJobId string = deployJobs ? jobs.outputs.masterDataSyncJobId : ''
output jobsKpiAggregateJobId string = deployJobs ? jobs.outputs.kpiAggregateJobId : ''
output jobsRetentionSweepJobId string = deployJobs ? jobs.outputs.retentionSweepJobId : ''
output jobsDisDriftCheckJobId string = deployJobs ? jobs.outputs.disDriftCheckJobId : ''
output jobsDlqDrainJobId string = deployJobs ? jobs.outputs.dlqDrainJobId : ''
