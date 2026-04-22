// =============================================================================
//  Azure API Management — COMP-004 TASK-001
// -----------------------------------------------------------------------------
//  One APIM instance per environment. Standard v2 tier (non-prod) / Premium
//  v2 tier (prod) — Standard v2 is a major cost win over Premium while
//  preserving VNet integration and JWT-validation performance at our volumes.
//
//  Positioned between Front Door (north) and ACA internal ingress (south):
//
//      AFD Premium  ──(Private Link)──►  APIM  ──(private DNS)──►  api.ca-internal
//
//  Key design points:
//    - `publicNetworkAccess: 'Disabled'` — traffic arrives only via the AFD
//      Private Link approval; nothing public reaches the gateway directly.
//    - Named values pull from Key Vault via Managed Identity so the
//      APIM-hosted policies never hard-code issuer URLs or secrets.
//    - App Insights diag settings wire into the env LAW + App Insights
//      resource so every request participates in the same telemetry model
//      as the backend services.
//    - Developer portal enabled — needed for partner onboarding (Tomra
//      technicians) but the CSS will be overridden to match DRS brand.
// =============================================================================

@description('Azure region — prod is West Europe, non-prod tracks the env default.')
param location string = 'westeurope'

@description('Environment short code.')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('APIM instance name — per env.')
param apimName string = 'apim-vorespant-${environmentName}-we'

@description('Publisher email on the developer portal / email templates.')
param publisherEmail string = 'vorespant-ops@dansk-retursystem.dk'

@description('Publisher display name on the developer portal.')
param publisherName string = 'Dansk Retursystem — Vores Pant'

@description('APIM SKU: Premium for prod, Standard v2 otherwise.')
param sku object = environmentName == 'prod' ? {
  name: 'Premium_v2'
  capacity: 1
} : {
  name: 'StandardV2'
  capacity: 1
}

@description('VNet subnet for APIM (Premium) — leave empty in StandardV2.')
param subnetId string = ''

@description('Key Vault name — APIM pulls named values from here via MI.')
param keyVaultName string

@description('Application Insights resource id for request telemetry.')
param appInsightsId string

@description('Application Insights instrumentation key reference — named-value seeded from KV.')
param appInsightsInstrumentationKey string

@description('Log Analytics workspace id for diagnostic settings.')
param logAnalyticsWorkspaceId string

@description('External ID tenant issuer URL — e.g. https://vorespant.ciamlogin.com/.well-known/openid-configuration')
param externalIdIssuerUrl string = 'https://vorespant.ciamlogin.com/vorespant.ciamlogin.com/v2.0/.well-known/openid-configuration'

@description('Workforce tenant issuer URL — e.g. https://login.microsoftonline.com/dansk-retursystem.dk/v2.0/.well-known/openid-configuration')
param workforceIssuerUrl string = 'https://login.microsoftonline.com/dansk-retursystem.dk/v2.0/.well-known/openid-configuration'

@description('Backend API (ACA) internal FQDN — e.g. vorespant-api.internal.{env}.westeurope.azurecontainerapps.io')
param backendApiFqdn string

var tags = {
  product:     'vorespant'
  component:   'apim'
  managed_by:  'bicep'
  environment: environmentName
}

// -----------------------------------------------------------------------------
// APIM service
// -----------------------------------------------------------------------------
resource apim 'Microsoft.ApiManagement/service@2023-09-01-preview' = {
  name: apimName
  location: location
  tags: tags
  sku: sku
  identity: { type: 'SystemAssigned' }
  properties: {
    publisherEmail: publisherEmail
    publisherName: publisherName
    publicNetworkAccess: 'Disabled'
    virtualNetworkType: !empty(subnetId) ? 'Internal' : 'None'
    virtualNetworkConfiguration: !empty(subnetId) ? {
      subnetResourceId: subnetId
    } : null
    apiVersionConstraint: {
      minApiVersion: '2023-05-01-preview'
    }
    // Client cert negotiation disabled — AFD handles TLS; APIM doesn't see mTLS
    customProperties: {
      'Microsoft.WindowsAzure.ApiManagement.Gateway.Security.Protocols.Tls10': 'false'
      'Microsoft.WindowsAzure.ApiManagement.Gateway.Security.Protocols.Tls11': 'false'
      'Microsoft.WindowsAzure.ApiManagement.Gateway.Security.Ciphers.TripleDes168': 'false'
    }
  }
}

// -----------------------------------------------------------------------------
// Grant APIM MI read access to the Key Vault (Secrets User role).
// RBAC-style KV — no access policies.
// -----------------------------------------------------------------------------
resource kv 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

resource kvSecretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(kv.id, apim.id, 'kv-secrets-user')
  scope: kv
  properties: {
    principalId: apim.identity.principalId
    principalType: 'ServicePrincipal'
    // Key Vault Secrets User (built-in role id)
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
  }
}

// -----------------------------------------------------------------------------
// Named values — issuer URLs + backend FQDN + instrumentation key
// -----------------------------------------------------------------------------
resource nvExternalIdIssuer 'Microsoft.ApiManagement/service/namedValues@2023-09-01-preview' = {
  parent: apim
  name: 'issuer-externalid'
  properties: {
    displayName: 'issuer-externalid'
    value: externalIdIssuerUrl
    secret: false
  }
}

resource nvWorkforceIssuer 'Microsoft.ApiManagement/service/namedValues@2023-09-01-preview' = {
  parent: apim
  name: 'issuer-workforce'
  properties: {
    displayName: 'issuer-workforce'
    value: workforceIssuerUrl
    secret: false
  }
}

resource nvBackendFqdn 'Microsoft.ApiManagement/service/namedValues@2023-09-01-preview' = {
  parent: apim
  name: 'backend-api-fqdn'
  properties: {
    displayName: 'backend-api-fqdn'
    value: backendApiFqdn
    secret: false
  }
}

resource nvAppInsightsKey 'Microsoft.ApiManagement/service/namedValues@2023-09-01-preview' = {
  parent: apim
  name: 'appinsights-instrumentation-key'
  properties: {
    displayName: 'appinsights-instrumentation-key'
    value: appInsightsInstrumentationKey
    secret: true
  }
}

// -----------------------------------------------------------------------------
// Application Insights logger
// -----------------------------------------------------------------------------
resource aiLogger 'Microsoft.ApiManagement/service/loggers@2023-09-01-preview' = {
  parent: apim
  name: 'appinsights'
  properties: {
    loggerType: 'applicationInsights'
    resourceId: appInsightsId
    credentials: {
      instrumentationKey: '{{${nvAppInsightsKey.name}}}'
    }
    description: 'Primary App Insights logger for request telemetry'
    isBuffered: true
  }
}

// Wire the logger to every API by default — individual APIs can override.
resource apimDiagnostic 'Microsoft.ApiManagement/service/diagnostics@2023-09-01-preview' = {
  parent: apim
  name: 'applicationinsights'
  properties: {
    alwaysLog: 'allErrors'
    loggerId: aiLogger.id
    sampling: { samplingType: 'fixed', percentage: environmentName == 'prod' ? 50 : 100 }
    frontend: {
      request:  { headers: [ 'x-correlation-id' ], body: { bytes: 0 } }
      response: { headers: [], body: { bytes: 0 } }
    }
    backend: {
      request:  { headers: [ 'x-correlation-id' ], body: { bytes: 0 } }
      response: { headers: [], body: { bytes: 0 } }
    }
    verbosity: 'information'
  }
}

// -----------------------------------------------------------------------------
// Diagnostic settings → LAW
// -----------------------------------------------------------------------------
resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-apim-${environmentName}'
  scope: apim
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'GatewayLogs',     enabled: true, retentionPolicy: { enabled: false, days: 0 } }
      { category: 'WebSocketConnectionLogs', enabled: true, retentionPolicy: { enabled: false, days: 0 } }
    ]
    metrics: [
      { category: 'AllMetrics', enabled: true, retentionPolicy: { enabled: false, days: 0 } }
    ]
  }
}

output apimId string = apim.id
output apimName string = apim.name
output apimHostname string = '${apim.name}.azure-api.net'
output apimPrincipalId string = apim.identity.principalId
