// =============================================================================
//  Azure Front Door — COMP-003 TASK-001
// -----------------------------------------------------------------------------
//  Single Front Door Premium profile serves every environment via per-env
//  endpoints. Premium is non-negotiable: we rely on Private Link to APIM so
//  the APIM ingress never needs to be public, plus the managed Bot Manager
//  rule set + custom domain TLS at the edge.
//
//  Topology:
//    afd-vorespant-prd (profile)
//      ├── app-vorespant-{env}   (endpoint per env)
//      │    └── routes: /*                   → origin group 'web-{env}'
//      └── api-vorespant-{env}   (endpoint per env)
//           └── routes: /*                   → origin group 'api-{env}'
//                       (path pattern /api/* strip to /* before origin)
//
//  Custom domains (prod only at GA):
//    app.vorespant.dk   → app-vorespant-prod endpoint
//    api.vorespant.dk   → api-vorespant-prod endpoint
//
//  Non-prod uses the Azure-assigned *.azurefd.net hostnames until the product
//  goes GA; keeping the wildcard domain out of non-prod cuts cert-rotation
//  surface.
// =============================================================================

@description('Azure region (documentation only — Front Door is global).')
param location string = 'global'

@description('Environment short code. Endpoints are named per env so one profile fronts dev + staging + prod.')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Front Door profile name — shared resource, deployed once into the prod subscription.')
param profileName string = 'afd-vorespant-prd'

@description('APIM public hostname for this environment, e.g. apim-vorespant-prod-we.azure-api.net.')
param apimHostname string

@description('Web portal public hostname (Static Web Apps) for this environment.')
param webHostname string

@description('Resource id of the WAF policy to link — produced by frontdoor-waf.bicep.')
param wafPolicyId string

@description('Log Analytics workspace id for diagnostic settings.')
param logAnalyticsWorkspaceId string

@description('If true, bind custom domain app.vorespant.dk + api.vorespant.dk to this env.')
param bindCustomDomain bool = environmentName == 'prod'

@description('Resource ids of the APIM instance for Private Link origin (optional — empty means public origin).')
param apimPrivateLinkResourceId string = ''

var tags = {
  product:       'vorespant'
  component:     'frontdoor'
  managed_by:    'bicep'
  environment:   environmentName
}

// -----------------------------------------------------------------------------
// Front Door profile (Premium — required for Private Link + Bot Manager)
// -----------------------------------------------------------------------------
resource profile 'Microsoft.Cdn/profiles@2023-05-01' = {
  name: profileName
  location: location
  sku: { name: 'Premium_AzureFrontDoor' }
  identity: { type: 'SystemAssigned' }
  tags: tags
  properties: {
    originResponseTimeoutSeconds: 60
  }
}

// -----------------------------------------------------------------------------
// Endpoints — one per env
// -----------------------------------------------------------------------------
resource appEndpoint 'Microsoft.Cdn/profiles/afdEndpoints@2023-05-01' = {
  parent: profile
  name: 'app-vorespant-${environmentName}'
  location: location
  tags: tags
  properties: {
    enabledState: 'Enabled'
  }
}

resource apiEndpoint 'Microsoft.Cdn/profiles/afdEndpoints@2023-05-01' = {
  parent: profile
  name: 'api-vorespant-${environmentName}'
  location: location
  tags: tags
  properties: {
    enabledState: 'Enabled'
  }
}

// -----------------------------------------------------------------------------
// Origin groups
// -----------------------------------------------------------------------------
resource webOriginGroup 'Microsoft.Cdn/profiles/originGroups@2023-05-01' = {
  parent: profile
  name: 'web-${environmentName}'
  properties: {
    loadBalancingSettings: {
      sampleSize: 4
      successfulSamplesRequired: 3
      additionalLatencyInMilliseconds: 50
    }
    healthProbeSettings: {
      probePath: '/health'
      probeRequestType: 'GET'
      probeProtocol: 'Https'
      probeIntervalInSeconds: 30
    }
    sessionAffinityState: 'Disabled'
  }
}

resource apiOriginGroup 'Microsoft.Cdn/profiles/originGroups@2023-05-01' = {
  parent: profile
  name: 'api-${environmentName}'
  properties: {
    loadBalancingSettings: {
      sampleSize: 4
      successfulSamplesRequired: 3
      additionalLatencyInMilliseconds: 50
    }
    healthProbeSettings: {
      // APIM exposes /status-0123456789abcdef by default — cheap + stable
      probePath: '/status-0123456789abcdef'
      probeRequestType: 'GET'
      probeProtocol: 'Https'
      probeIntervalInSeconds: 30
    }
    sessionAffinityState: 'Disabled'
  }
}

// -----------------------------------------------------------------------------
// Origins
// -----------------------------------------------------------------------------
resource webOrigin 'Microsoft.Cdn/profiles/originGroups/origins@2023-05-01' = {
  parent: webOriginGroup
  name: 'web-${environmentName}-origin'
  properties: {
    hostName: webHostname
    httpPort: 80
    httpsPort: 443
    originHostHeader: webHostname
    priority: 1
    weight: 1000
    enabledState: 'Enabled'
    enforceCertificateNameCheck: true
  }
}

resource apiOrigin 'Microsoft.Cdn/profiles/originGroups/origins@2023-05-01' = {
  parent: apiOriginGroup
  name: 'api-${environmentName}-origin'
  properties: {
    hostName: apimHostname
    httpPort: 80
    httpsPort: 443
    originHostHeader: apimHostname
    priority: 1
    weight: 1000
    enabledState: 'Enabled'
    enforceCertificateNameCheck: true
    sharedPrivateLinkResource: empty(apimPrivateLinkResourceId) ? null : {
      privateLink: { id: apimPrivateLinkResourceId }
      groupId: 'Gateway'
      privateLinkLocation: 'westeurope'
      requestMessage: 'Front Door Premium shared PE for vorespant-${environmentName} APIM'
    }
  }
}

// -----------------------------------------------------------------------------
// Routes
// -----------------------------------------------------------------------------
resource webRoute 'Microsoft.Cdn/profiles/afdEndpoints/routes@2023-05-01' = {
  parent: appEndpoint
  name: 'web-default'
  properties: {
    originGroup: { id: webOriginGroup.id }
    supportedProtocols: [ 'Http', 'Https' ]
    patternsToMatch: [ '/*' ]
    httpsRedirect: 'Enabled'
    forwardingProtocol: 'HttpsOnly'
    linkToDefaultDomain: 'Enabled'
    enabledState: 'Enabled'
    cacheConfiguration: {
      queryStringCachingBehavior: 'IgnoreQueryString'
      compressionSettings: {
        isCompressionEnabled: true
        contentTypesToCompress: [
          'application/javascript'
          'application/json'
          'application/xml'
          'text/css'
          'text/html'
          'text/javascript'
          'text/plain'
          'image/svg+xml'
        ]
      }
    }
  }
  dependsOn: [ webOrigin ]
}

resource apiRoute 'Microsoft.Cdn/profiles/afdEndpoints/routes@2023-05-01' = {
  parent: apiEndpoint
  name: 'api-default'
  properties: {
    originGroup: { id: apiOriginGroup.id }
    supportedProtocols: [ 'Http', 'Https' ]
    patternsToMatch: [ '/api/*' ]
    httpsRedirect: 'Enabled'
    forwardingProtocol: 'HttpsOnly'
    linkToDefaultDomain: 'Enabled'
    enabledState: 'Enabled'
    // APIM maps /api/v1/* to its own /api/v1/* — no prefix strip required
    cacheConfiguration: null
  }
  dependsOn: [ apiOrigin ]
}

// -----------------------------------------------------------------------------
// Custom domains (prod only)
// -----------------------------------------------------------------------------
resource appCustomDomain 'Microsoft.Cdn/profiles/customDomains@2023-05-01' = if (bindCustomDomain) {
  parent: profile
  name: 'app-vorespant-dk'
  properties: {
    hostName: 'app.vorespant.dk'
    tlsSettings: {
      certificateType: 'ManagedCertificate'
      minimumTlsVersion: 'TLS12'
    }
  }
}

resource apiCustomDomain 'Microsoft.Cdn/profiles/customDomains@2023-05-01' = if (bindCustomDomain) {
  parent: profile
  name: 'api-vorespant-dk'
  properties: {
    hostName: 'api.vorespant.dk'
    tlsSettings: {
      certificateType: 'ManagedCertificate'
      minimumTlsVersion: 'TLS12'
    }
  }
}

// -----------------------------------------------------------------------------
// Security policy — link WAF to both endpoints
// -----------------------------------------------------------------------------
resource securityPolicy 'Microsoft.Cdn/profiles/securityPolicies@2023-05-01' = {
  parent: profile
  name: 'waf-${environmentName}'
  properties: {
    parameters: {
      type: 'WebApplicationFirewall'
      wafPolicy: { id: wafPolicyId }
      associations: [
        {
          domains: [
            { id: appEndpoint.id }
            { id: apiEndpoint.id }
          ]
          patternsToMatch: [ '/*' ]
        }
      ]
    }
  }
}

// -----------------------------------------------------------------------------
// Diagnostic settings
// -----------------------------------------------------------------------------
resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-frontdoor-${environmentName}'
  scope: profile
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'FrontDoorAccessLog',                    enabled: true, retentionPolicy: { enabled: false, days: 0 } }
      { category: 'FrontDoorWebApplicationFirewallLog',    enabled: true, retentionPolicy: { enabled: false, days: 0 } }
      { category: 'FrontDoorHealthProbeLog',               enabled: true, retentionPolicy: { enabled: false, days: 0 } }
    ]
    metrics: [
      { category: 'AllMetrics', enabled: true, retentionPolicy: { enabled: false, days: 0 } }
    ]
  }
}

output profileId string = profile.id
output appEndpointHostname string = appEndpoint.properties.hostName
output apiEndpointHostname string = apiEndpoint.properties.hostName
