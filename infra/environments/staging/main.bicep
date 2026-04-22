// Vores Pant — staging environment entry point
targetScope = 'subscription'

@description('Short git SHA of the image to deploy')
param image_tag string = 'local'

@description('Azure region')
param location string = 'westeurope'

@description('Environment name')
param environment string = 'staging'

@description('Object id of the github-vorespant-staging Workload Identity App Registration')
param githubWifPrincipalId string = ''

@description('Object ids of the user-assigned Managed Identities for each Container App in this env')
param containerAppPrincipalIds array = []

@description('Container App resource ids — restart-count alerts deploy one per id')
param containerAppIds array = []

@description('Display name of the Entra group that acts as the SQL AD admin in staging')
param sqlAadAdminGroupDisplayName string = 'drs-vorespant-staging-sql-admin'

@description('Object id (GUID) of the Entra group used as the SQL AD admin in staging')
param sqlAadAdminGroupObjectId string = ''

@description('Public hostname for the availability test — staging default points at portal')
param publicHealthHost string = 'api.vorespant-staging.dk'

@description('Flip to true once KV secrets Teams-Webhook-Alerts + PagerDuty-RoutingKey-Platform have been seeded')
param deployAlerts bool = false

@description('Flip to true once ACA has deployed and the backend FQDN is known. Provisions APIM + WAF.')
param deployEdge bool = false

@description('Backend API internal FQDN (ACA). Required when deployEdge is true.')
param backendApiFqdn string = ''

@description('MSAL client id for the staging workforce-tenant App Registration. Override via pipeline var.')
param msalClientIdWeb string = '00000000-0000-0000-0000-000000000000'

@description('Sentry DSN for vorespant-web-staging (optional).')
param sentryDsnWeb string = ''

@description('Override to pin a specific web hostname into AFD — leave empty to use the SWA-assigned default hostname.')
param webHostnameOverride string = ''

// ---------------------------------------------------------------------------
//  Notifications worker (COMP-006 TASK-003) — flipped once COMP-005 has
//  landed the ACA environment + worker MI, and both FCM + ACS KV secrets
//  have been seeded. Staging mirrors production with real credentials, but
//  sender addresses land in a QA inbox / phone, never a live store.
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the worker MI, and the worker image has been pushed to ACR.')
param deployNotificationsWorker bool = false

@description('Resource id of the shared ACA environment. Required when deployNotificationsWorker is true.')
param containerAppsEnvironmentId string = ''

@description('Resource id of the notifications-worker user-assigned managed identity. Required when deployNotificationsWorker is true.')
param notificationsWorkerIdentityId string = ''

@description('Registry login server, e.g. crvorespantshared.azurecr.io. Required when deployNotificationsWorker is true.')
param notificationsRegistryServer string = ''

@description('Key Vault secret name for FCM credentials JSON. Staging default matches prod so the stub-mode gate stays symmetric.')
param fcmCredentialsSecretName string = 'Fcm-CredentialsJson'

@description('Key Vault secret name for ACS connection string.')
param acsConnectionSecretName string = 'Acs-Connection'

@description('Verified ACS email sender for staging. Default routes to the QA inbox — never set this to a live store address.')
param acsEmailFrom string = 'donotreply@staging.mail.vorespant.dk'

@description('ACS SMS sender ID for staging. Pre-registered with the DK SMS regulator under the staging label.')
param acsSmsFrom string = 'VPSTG'

// ---------------------------------------------------------------------------
//  DIS adapter (COMP-007 TASK-003) — flipped once COMP-005 has landed the
//  ACA environment + dis-adapter MI, and the Dis-ClientSecret-Primary KV
//  secret has been seeded by DRS ops. Staging runs against the DIS sandbox
//  facade so the Polly pipelines, token cache and circuit metrics all
//  exercise production code paths before production does.
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the dis-adapter MI, and the dis-adapter image has been pushed to ACR.')
param deployDisAdapter bool = false

@description('Resource id of the dis-adapter user-assigned managed identity. Required when deployDisAdapter is true.')
param disAdapterIdentityId string = ''

@description('Registry login server for the dis-adapter image. Required when deployDisAdapter is true.')
param disAdapterRegistryServer string = ''

@description('Upstream DIS facade base URL. Staging default points at the DIS sandbox.')
param disBaseUrl string = 'https://dis-sandbox.dansk-retursystem.dk'

@description('DIS OAuth2 token endpoint.')
param disTokenUrl string = 'https://dis-sandbox.dansk-retursystem.dk/oauth2/token'

@description('DIS OAuth2 client id (override via pipeline var when rotated).')
param disClientId string = ''

@description('DIS OAuth2 scope.')
param disScope string = 'api://dis/.default'

@description('Key Vault secret name for the DIS OAuth2 client secret. Matches seed-keyvault.sh catalogue.')
param disClientSecretName string = 'Dis-ClientSecret-Primary'

// ---------------------------------------------------------------------------
//  Scheduled jobs (COMP-008 TASK-002) — flipped once COMP-005 has landed the
//  ACA environment + the jobs MI, and the vorespant-jobs image has been
//  pushed to ACR. Staging threads the DIS adapter's internal FQDN through so
//  master-data-sync + dis-drift-check exercise real code paths against the
//  DIS sandbox (same facade the dis-adapter itself talks to).
// ---------------------------------------------------------------------------

@description('Flip to true once COMP-005 has landed the ACA environment + the jobs MI, and the vorespant-jobs image has been pushed to ACR.')
param deployJobs bool = false

@description('Resource id of the jobs user-assigned managed identity. Required when deployJobs is true.')
param jobsIdentityId string = ''

@description('Registry login server for the jobs image, e.g. crvorespantshared.azurecr.io. Required when deployJobs is true.')
param jobsRegistryServer string = ''

@description('DIS adapter internal FQDN (https://...) threaded into master-data-sync + dis-drift-check. Staging default: set to the dis-adapter ACA internal FQDN after deployDisAdapter=true.')
param jobsDisBaseUrl string = ''

var product = 'vorespant'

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
//  Monitoring — LAW + App Insights (provisioned first)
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
//  Workbooks + alerts
// ---------------------------------------------------------------------------

// ---------------------------------------------------------------------------
//  Azure SQL — serverless, geo-redundant backups, no PE yet (COMP-005)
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
    subnetId: ''
    privateDnsZoneId: ''
    lockDatabase: false
  }
}

// ---------------------------------------------------------------------------
//  Redis cache — redis-vorespant-staging-we. Basic C0 (non-prod stays cheap).
//  publicNetworkAccess Disabled, PE deferred until COMP-005 VNet lands.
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
//  Storage — st-vorespant-staging-we<hash>. Standard_ZRS (3-zone redundancy in
//  West Europe). Same security posture as prod; staging is the pre-prod rehearsal
//  surface so storage tier must match within-region semantics exactly.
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
//  Service Bus — sb-vorespant-staging-we. Standard tier, identical topology
//  to prod so staging verifies the exact subscription + DLQ semantics.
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

resource kvRef 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  scope: rg
  name: keyvault.outputs.vaultName
}

// ---------------------------------------------------------------------------
//  Edge — WAF + APIM (staging runs in Detection mode; prod will flip to Block)
// ---------------------------------------------------------------------------

module waf '../../modules/frontdoor-waf.bicep' = if (deployEdge) {
  scope: rg
  name: 'waf'
  params: {
    environmentName: environment
  }
}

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
// ---------------------------------------------------------------------------

module web './web.bicep' = {
  scope: rg
  name: 'web'
  params: {
    location: location
    logAnalyticsWorkspaceId: monitoring.outputs.workspaceId
    apiBaseUrl: ''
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

// ---------------------------------------------------------------------------
//  Notifications worker Container App — COMP-006 TASK-003
//  Headless, queue-driven. KEDA scale rule against the `notifications` topic's
//  `notifications-worker` subscription. Staging uses the staging FCM creds +
//  ACS connection, with sender addresses pointed at a QA-owned inbox/phone.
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
    acsEmailFrom: acsEmailFrom
    acsSmsFrom: acsSmsFrom
  }
}

// ---------------------------------------------------------------------------
//  DIS adapter Container App — COMP-007 TASK-003
//  Internal-ingress Container App. Staging points at the DIS sandbox facade;
//  the dis-adapter MI must be present in containerAppPrincipalIds so the KV
//  role-assignment loop grants it Secrets User.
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
    // See dev/main.bicep note — this scope needs the database id, not server.
    sqlServerId: sql.outputs.databaseId
    serviceBusNamespaceId: servicebus.outputs.namespaceId
    publicHealthHost: publicHealthHost
    teamsWebhookUrl: kvRef.getSecret('Teams-Webhook-Alerts')
    pagerDutyRoutingKey: kvRef.getSecret('PagerDuty-RoutingKey-Platform')
  }
}

// ---------------------------------------------------------------------------
//  Scheduled Jobs — COMP-008 TASK-002
//  Five ACA Jobs: four scheduled + one manual (dlq-drain). Staging retries
//  tighten to 1 so a transient failure surfaces in the Jobs.FailureRate.High
//  alert instead of being masked by retries.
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
