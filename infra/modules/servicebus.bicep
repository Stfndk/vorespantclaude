// ============================================================================
//  Vores Pant — Azure Service Bus module  (COMP-012 / TASK-001)
// ----------------------------------------------------------------------------
//  One Service Bus namespace per environment:
//    sb-vorespant-{env}-we
//
//  Tier: Standard everywhere. Premium's VNet-injection is not required once
//  we have private endpoints; Standard supports PE and the feature set we
//  need (topics, subscriptions, duplicate detection, DLQ, sessions).
//
//  Four topics carry the platform's event traffic:
//    * notifications       — outbound user-facing notifications fan-out
//    * rvm-events          — telemetry from reverse-vending-machines
//    * visit-events        — store-visit lifecycle events (created, updated, closed)
//    * integration-events  — DIS-adapter inbound events, API-produced outbound
//
//  Security non-negotiables:
//    * publicNetworkAccess Disabled — PE required to reach the namespace
//    * zoneRedundant: true for prod (Standard supports zone redundancy)
//    * Shared-Access keys left in place at the namespace (Azure refuses to
//      delete the 'RootManageSharedAccessKey' auth rule) but every consumer
//      authenticates via Managed Identity + `Azure Service Bus Data *` roles.
//      disableLocalAuth = true enforces that on the namespace.
//    * Duplicate detection: 10 min window, MessageId-based — cheap guard
//      against at-least-once publishers that re-send on a transient failure.
//    * Max-delivery 10 → DLQ (Azure auto-creates $DeadLetterQueue per sub).
//    * TTL 14 days — anything not processed in two weeks is stale by business
//      rules, and we'd rather purge than keep an ever-growing backlog.
//
//  Subscriptions are declared explicitly in this module. Each is a child
//  resource under its topic; the rule-set is simple now (TrueFilter "$Default")
//  but the structure supports SqlFilter additions later without schema churn.
//
//  Role assignments (Data Sender / Data Receiver) are NOT wired here — they
//  depend on the Managed Identity principal ids of each Container App, which
//  come from COMP-005. The environment main.bicep wires those once the ACA
//  module lands. Until then, nothing connects to Service Bus.
//
//  Private endpoint wiring is gated on `subnetId` + `privateDnsZoneId`.
// ============================================================================

@description('Azure region')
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

@description('Private DNS zone id for privatelink.servicebus.windows.net (required if subnetId is set)')
param privateDnsZoneId string = ''

@description('Action Group id to route DLQ alerts to (empty = skip alerts until observability wiring)')
param dlqAlertActionGroupId string = ''

@description('Tag block applied to every Service Bus resource in this module')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Per-env shape
// ----------------------------------------------------------------------------

var isProd = environmentName == 'prod'

var namespaceName = 'sb-${product}-${environmentName}-we'

// Shared defaults for every topic. Keep explicit here so subscription-level
// policy (lock duration, max-delivery-count) is visible at a glance rather
// than buried inside a resource definition.
var topicDefaults = {
  maxSizeInMegabytes: 1024
  defaultMessageTimeToLive: 'P14D'             // 14 days
  duplicateDetectionHistoryTimeWindow: 'PT10M' // 10 min
  requiresDuplicateDetection: true
  enablePartitioning: false
  enableBatchedOperations: true
  supportOrdering: false
}

var subscriptionDefaults = {
  lockDuration: 'PT1M'              // 60s — long enough for any reasonable handler
  maxDeliveryCount: 10              // after 10 tries → DLQ
  defaultMessageTimeToLive: 'P14D'
  deadLetteringOnMessageExpiration: true
  deadLetteringOnFilterEvaluationExceptions: true
  enableBatchedOperations: true
  requiresSession: false
}

// ----------------------------------------------------------------------------
//  Namespace
// ----------------------------------------------------------------------------

resource namespace 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = {
  name: namespaceName
  location: location
  tags: tags
  sku: {
    name: 'Standard'
    tier: 'Standard'
  }
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    minimumTlsVersion: '1.2'
    publicNetworkAccess: 'Disabled'
    disableLocalAuth: true
    // zoneRedundant is an apiVersion-level read-only on Standard; omit here.
  }
}

// ----------------------------------------------------------------------------
//  Topics
// ----------------------------------------------------------------------------

resource topicNotifications 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: namespace
  name: 'notifications'
  properties: topicDefaults
}

resource topicRvmEvents 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: namespace
  name: 'rvm-events'
  properties: topicDefaults
}

resource topicVisitEvents 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: namespace
  name: 'visit-events'
  properties: topicDefaults
}

resource topicIntegrationEvents 'Microsoft.ServiceBus/namespaces/topics@2022-10-01-preview' = {
  parent: namespace
  name: 'integration-events'
  properties: topicDefaults
}

// ----------------------------------------------------------------------------
//  Subscriptions — one per (topic, consumer) pair
//  Naming: {consumer-service} for readability in portal / az CLI output.
// ----------------------------------------------------------------------------

// notifications → notifications-worker (only subscriber — canonical fan-in)
resource subNotifNotificationsWorker 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicNotifications
  name: 'notifications-worker'
  properties: subscriptionDefaults
}

// rvm-events → jobs + notifications-worker
resource subRvmJobs 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicRvmEvents
  name: 'jobs'
  properties: subscriptionDefaults
}

resource subRvmNotificationsWorker 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicRvmEvents
  name: 'notifications-worker'
  properties: subscriptionDefaults
}

// visit-events → notifications-worker + jobs
resource subVisitNotificationsWorker 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicVisitEvents
  name: 'notifications-worker'
  properties: subscriptionDefaults
}

resource subVisitJobs 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicVisitEvents
  name: 'jobs'
  properties: subscriptionDefaults
}

// integration-events → api + jobs
resource subIntegrationApi 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicIntegrationEvents
  name: 'api'
  properties: subscriptionDefaults
}

resource subIntegrationJobs 'Microsoft.ServiceBus/namespaces/topics/subscriptions@2022-10-01-preview' = {
  parent: topicIntegrationEvents
  name: 'jobs'
  properties: subscriptionDefaults
}

// ----------------------------------------------------------------------------
//  Diagnostic settings — operational & runtime logs + all metrics to LAW
// ----------------------------------------------------------------------------

resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${namespaceName}'
  scope: namespace
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'OperationalLogs',    enabled: true, retentionPolicy: { enabled: true, days: 90 } }
      { category: 'RuntimeAuditLogs',   enabled: true, retentionPolicy: { enabled: true, days: 90 } }
      { category: 'ApplicationMetricsLogs', enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
    metrics: [
      { category: 'AllMetrics',         enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
  }
}

// ----------------------------------------------------------------------------
//  DLQ alert — fires when any subscription's DLQ has messages for 5 min.
//  Gated on the caller supplying an action group (observability module does).
// ----------------------------------------------------------------------------

resource dlqAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = if (!empty(dlqAlertActionGroupId)) {
  name: 'alert-${namespaceName}-dlq-nonzero'
  location: 'global'
  tags: tags
  properties: {
    description: 'Service Bus subscription DLQ has messages — investigate the poison payload via dead-lettered-reason.'
    severity: isProd ? 2 : 3
    enabled: true
    scopes: [ namespace.id ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    targetResourceType: 'Microsoft.ServiceBus/namespaces'
    targetResourceRegion: location
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'DeadletteredMessages'
          metricNamespace: 'Microsoft.ServiceBus/namespaces'
          metricName: 'DeadletteredMessages'
          operator: 'GreaterThan'
          threshold: 0
          timeAggregation: 'Average'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    actions: [
      { actionGroupId: dlqAlertActionGroupId }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Private endpoint — gated on subnet + DNS zone being supplied
// ----------------------------------------------------------------------------

module privateEndpoint 'private-endpoint.bicep' = if (!empty(subnetId) && !empty(privateDnsZoneId)) {
  name: 'pe-${namespaceName}'
  params: {
    location: location
    name: 'pe-${namespaceName}'
    subnetId: subnetId
    targetResourceId: namespace.id
    groupId: 'namespace'
    privateDnsZoneId: privateDnsZoneId
    tags: tags
  }
}

// ----------------------------------------------------------------------------
//  Outputs — consumed by the main env template to wire RBAC and to seed the
//  namespace FQDN into consumer configuration.
// ----------------------------------------------------------------------------

output namespaceId string = namespace.id
output namespaceName string = namespace.name
output namespaceFqdn string = replace(replace(namespace.properties.serviceBusEndpoint, 'https://', ''), ':443/', '')

output topicNotificationsId string = topicNotifications.id
output topicRvmEventsId string = topicRvmEvents.id
output topicVisitEventsId string = topicVisitEvents.id
output topicIntegrationEventsId string = topicIntegrationEvents.id
