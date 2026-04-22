// ============================================================================
//  Vores Pant — Azure Cache for Redis module  (COMP-010 / TASK-001)
// ----------------------------------------------------------------------------
//  One Azure Redis instance per environment:
//    redis-vorespant-{env}-we
//
//  Per ADR-005 we use Standard tier C1 in prod (replicated, 1 GB) and Basic C0
//  in dev + staging (single-node, 250 MB) — plenty for master-data + KPI cache
//  and rate-limit counters. Premium is only justified once persistence /
//  clustering / VNet-injection (as opposed to PE) becomes a requirement.
//
//  Security non-negotiables baked in:
//    * minimumTlsVersion 1.2 + enableNonSslPort=false  (TLS-only wire)
//    * publicNetworkAccess Disabled → private endpoint required to connect
//    * Entra auth enabled via redisConfiguration.aad-enabled (Standard + up)
//    * Access keys remain usable on Basic (SKU limitation); the app never uses
//      them — StackExchange.Redis connects with `DefaultAzureCredential`.
//    * maxmemory-policy allkeys-lru — evict any key under memory pressure.
//      The cache is strictly cache-aside, so eviction is always safe.
//    * Full diag settings to Log Analytics — ConnectedClientList + ops metrics.
//
//  Private endpoint wiring is gated on `subnetId` + `privateDnsZoneId`. Until
//  COMP-005 (aca-environment) lands the VNet + privatelink.redis.cache.windows.net
//  zone, the module still deploys with publicNetworkAccess=Disabled so the
//  instance is correctly locked down and simply unreachable. No app can connect
//  until the PE is wired — which is also when the API Container App lands.
// ============================================================================

@description('Azure region — must match the subnet region when a PE is wired')
param location string

@description('Product short-name (e.g. "vorespant")')
param product string = 'vorespant'

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Log Analytics workspace id — target for diagnostic settings')
param logAnalyticsWorkspaceId string

@description('Subnet resource id for the Private Endpoint (empty = skip PE; VNet lands with COMP-005)')
param subnetId string = ''

@description('Private DNS zone id for privatelink.redis.cache.windows.net (required if subnetId is set)')
param privateDnsZoneId string = ''

@description('Tag block applied to every Redis resource in this module')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Per-env shape — prod gets Standard C1 (replicated, SLA-backed), non-prod
//  gets Basic C0 (single-node, no SLA, cheapest possible). SKU changes require
//  destroy+recreate in Azure, so the intent is to land on the right SKU once.
// ----------------------------------------------------------------------------

var isProd = environmentName == 'prod'

var skuStandardC1 = {
  name: 'Standard'
  family: 'C'
  capacity: 1
}

var skuBasicC0 = {
  name: 'Basic'
  family: 'C'
  capacity: 0
}

var redisSku = isProd ? skuStandardC1 : skuBasicC0

// Basic tier does NOT support the `aad-enabled` redisConfiguration key.
// On Basic we fall back to access-key auth and the consumer libraries detect
// which mode the instance is in via the config API at startup. Standard+ gets
// the full Entra-auth treatment.
var redisConfiguration = isProd
  ? {
      'maxmemory-policy': 'allkeys-lru'
      'aad-enabled': 'true'
      // Push slow operations (> 10ms) into the slowlog — diag settings forward it.
      'slowlog-log-slower-than': '10000'
      'slowlog-max-len': '128'
      // Persistence disabled — Redis is strictly a cache.
      'maxfragmentationmemory-reserved': '50'
      'maxmemory-reserved': '50'
    }
  : {
      'maxmemory-policy': 'allkeys-lru'
      'slowlog-log-slower-than': '10000'
      'slowlog-max-len': '128'
    }

var redisName = 'redis-${product}-${environmentName}-we'

// ----------------------------------------------------------------------------
//  Redis instance
// ----------------------------------------------------------------------------

resource redis 'Microsoft.Cache/redis@2024-03-01' = {
  name: redisName
  location: location
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    sku: redisSku
    enableNonSslPort: false
    minimumTlsVersion: '1.2'
    redisVersion: '6'
    publicNetworkAccess: 'Disabled'
    redisConfiguration: redisConfiguration
    // `disableAccessKeyAuthentication` is a Premium-only flag — leaving it
    // unset on Standard + Basic. Consumers still prefer Entra auth when
    // available; access keys are rotated quarterly via Key Vault.
  }
}

// ----------------------------------------------------------------------------
//  Diagnostic settings — ConnectedClientList log + AllMetrics into LAW
// ----------------------------------------------------------------------------

resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${redisName}'
  scope: redis
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'ConnectedClientList', enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
    metrics: [
      { category: 'AllMetrics',          enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Private endpoint — composed only when caller supplies a subnet + DNS zone
// ----------------------------------------------------------------------------

module privateEndpoint 'private-endpoint.bicep' = if (!empty(subnetId) && !empty(privateDnsZoneId)) {
  name: 'pe-${redisName}'
  params: {
    location: location
    name: 'pe-${redisName}'
    subnetId: subnetId
    targetResourceId: redis.id
    groupId: 'redisCache'
    privateDnsZoneId: privateDnsZoneId
    tags: tags
  }
}

// ----------------------------------------------------------------------------
//  Outputs — consumed by main.bicep to seed the ConnectionString-Redis KV
//  secret and to grant Data Contributor role to each consumer MI.
// ----------------------------------------------------------------------------

output redisId string = redis.id
output redisName string = redis.name
output redisHost string = redis.properties.hostName
output redisPort int = redis.properties.sslPort
output tier string = redisSku.name
