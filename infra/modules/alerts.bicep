// ============================================================================
//  Vores Pant — Azure Monitor alerts + Action Groups  (COMP-016 / TASK-002)
// ----------------------------------------------------------------------------
//  Defines the full alert catalogue as Bicep so everything is reviewable and
//  roll-back-able. Two Action Groups per environment:
//
//    ag-vorespant-{env}-p1  →  PagerDuty (Events API v2)  + Teams  + email
//    ag-vorespant-{env}-p2  →  Teams  + email
//
//  Severity model matches docs/observability/alert-catalog.md. Keep that doc
//  and this file in lock-step.
//
//  Resource IDs that don't exist yet (SQL, Service Bus, DIS adapter) are
//  optional params — the corresponding alerts deploy only when the id is
//  non-empty. That way we can land this module now and light the alerts up
//  as each dependency lands without revisiting this file.
// ============================================================================

@description('Azure region')
param location string

@description('Product short-name')
param product string

@description('Environment short-name')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Log Analytics workspace id — scope for all log/scheduled-query alerts')
param workspaceId string

@description('Application Insights component id — scope for availability test + p95 metric alerts')
param appInsightsId string

@description('Container App resource ids that should fire a restart-count alert (empty = skip)')
param containerAppIds array = []

@description('Azure SQL server or PostgreSQL Flexible Server id for DB CPU alert (empty = skip)')
param sqlServerId string = ''

@description('Service Bus namespace id for DLQ depth alert (empty = skip)')
param serviceBusNamespaceId string = ''

@description('Public hostname to exercise with the availability test (empty = skip)')
param publicHealthHost string = ''

@description('Teams incoming webhook URL — referenced by Bicep from KV so no secret in source')
@secure()
param teamsWebhookUrl string

@description('PagerDuty integration key (Events API v2 routing key) — KV-backed')
@secure()
param pagerDutyRoutingKey string

@description('Distribution list that receives both severities')
param alertEmail string = 'platform@dansk-retursystem.dk'

@description('Tag block')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Action Groups
// ----------------------------------------------------------------------------

var agP1Name = 'ag-${product}-${environmentName}-p1'
var agP2Name = 'ag-${product}-${environmentName}-p2'

// PagerDuty uses an Azure Monitor "webhook" receiver — the integration type is
// "Azure Monitor" on the PagerDuty side and expects the default event schema.
// Short name must be ≤ 12 characters.

resource agP1 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: agP1Name
  location: 'Global'
  tags: tags
  properties: {
    groupShortName: 'vp${environmentName}p1'
    enabled: true
    emailReceivers: [
      {
        name: 'platform-email'
        emailAddress: alertEmail
        useCommonAlertSchema: true
      }
    ]
    webhookReceivers: [
      {
        name: 'teams'
        serviceUri: teamsWebhookUrl
        useCommonAlertSchema: true
      }
      {
        name: 'pagerduty'
        // PagerDuty Events API v2 — integration-configured endpoint. Azure Monitor
        // posts the common alert schema which PagerDuty's "Azure Monitor" integration
        // understands. Routing key travels in the URL (not the body) for this integration.
        serviceUri: 'https://events.pagerduty.com/integration/${pagerDutyRoutingKey}/enqueue'
        useCommonAlertSchema: true
      }
    ]
  }
}

resource agP2 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: agP2Name
  location: 'Global'
  tags: tags
  properties: {
    groupShortName: 'vp${environmentName}p2'
    enabled: true
    emailReceivers: [
      {
        name: 'platform-email'
        emailAddress: alertEmail
        useCommonAlertSchema: true
      }
    ]
    webhookReceivers: [
      {
        name: 'teams'
        serviceUri: teamsWebhookUrl
        useCommonAlertSchema: true
      }
    ]
  }
}

// ============================================================================
//  Metric alerts (Azure Monitor metricAlerts)
// ============================================================================

// ----------------------------------------------------------------------------
//  5xx spike — API App Insights requests/failed where resultCode startswith '5'
//  Evaluated every 1m over 5m, fires if rate > 10/min.
// ----------------------------------------------------------------------------

resource alert5xxSpike 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'alert-${product}-${environmentName}-5xx-spike'
  location: 'Global'
  tags: tags
  properties: {
    description: 'API returning 5xx responses at >10/min — possible regression or dependency outage'
    severity: 1 // P1
    enabled: true
    scopes: [ appInsightsId ]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'Failed5xx'
          metricNamespace: 'microsoft.insights/components'
          metricName: 'requests/failed'
          operator: 'GreaterThan'
          threshold: 50 // 50 over 5m = 10/min
          timeAggregation: 'Count'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    autoMitigate: true
    actions: [
      { actionGroupId: agP1.id }
    ]
  }
}

// ----------------------------------------------------------------------------
//  p95 latency — App Insights requests/duration, average aggregation as proxy
//  (Azure Monitor metric alerts do not support native percentile aggregation;
//  percentile-accurate firing uses the log alert below on AppRequests).
//  This average-based alert is a coarse early signal; the log alert is the
//  authoritative p95 watcher.
// ----------------------------------------------------------------------------

resource alertDurationAvg 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'alert-${product}-${environmentName}-latency-avg'
  location: 'Global'
  tags: tags
  properties: {
    description: 'API average request duration > 800ms over 10m — investigate before SLO breach'
    severity: 2 // P2
    enabled: true
    scopes: [ appInsightsId ]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT10M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'AvgDuration'
          metricNamespace: 'microsoft.insights/components'
          metricName: 'requests/duration'
          operator: 'GreaterThan'
          threshold: 800
          timeAggregation: 'Average'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    autoMitigate: true
    actions: [
      { actionGroupId: agP2.id }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Container App restart count — one alert per Container App id passed in
//  Metric: 'Restarts' on Microsoft.App/containerApps, >2 in 10m → P1
// ----------------------------------------------------------------------------

resource alertContainerRestarts 'Microsoft.Insights/metricAlerts@2018-03-01' = [for (appId, i) in containerAppIds: {
  name: 'alert-${product}-${environmentName}-restarts-${i}'
  location: 'Global'
  tags: tags
  properties: {
    description: 'Container App restarted >2 times in 10m — crash loop or health probe failure'
    severity: 1
    enabled: true
    scopes: [ appId ]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT10M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'Restarts'
          metricNamespace: 'microsoft.app/containerapps'
          metricName: 'RestartCount'
          operator: 'GreaterThan'
          threshold: 2
          timeAggregation: 'Total'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    autoMitigate: true
    actions: [
      { actionGroupId: agP1.id }
    ]
  }
}]

// ----------------------------------------------------------------------------
//  DB CPU > 80% over 15m — activated when sqlServerId is provided (COMP-009)
// ----------------------------------------------------------------------------

resource alertDbCpu 'Microsoft.Insights/metricAlerts@2018-03-01' = if (!empty(sqlServerId)) {
  name: 'alert-${product}-${environmentName}-db-cpu'
  location: 'Global'
  tags: tags
  properties: {
    description: 'Database CPU sustained >80% for 15m — scale up or investigate runaway query'
    severity: 2
    enabled: true
    scopes: [ sqlServerId ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'CpuPct'
          // Works for Azure SQL (microsoft.sql/servers/databases → cpu_percent) and
          // PostgreSQL Flexible Server (microsoft.dbforpostgresql/flexibleservers → cpu_percent).
          // sql.bicep / postgres.bicep must align the metric namespace when that lands.
          metricName: 'cpu_percent'
          operator: 'GreaterThan'
          threshold: 80
          timeAggregation: 'Average'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    autoMitigate: true
    actions: [
      { actionGroupId: agP2.id }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Service Bus DLQ depth > 0 — activated when serviceBusNamespaceId provided
// ----------------------------------------------------------------------------

resource alertSbDlq 'Microsoft.Insights/metricAlerts@2018-03-01' = if (!empty(serviceBusNamespaceId)) {
  name: 'alert-${product}-${environmentName}-sb-dlq'
  location: 'Global'
  tags: tags
  properties: {
    description: 'Service Bus dead-letter queue contains messages — consumer failure or poison payload'
    severity: 2
    enabled: true
    scopes: [ serviceBusNamespaceId ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'DeadLetters'
          metricName: 'DeadletteredMessages'
          operator: 'GreaterThan'
          threshold: 0
          timeAggregation: 'Maximum'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    autoMitigate: false
    actions: [
      { actionGroupId: agP2.id }
    ]
  }
}

// ============================================================================
//  Log alerts (scheduledQueryRules) — Kusto over Log Analytics
// ============================================================================

// Log alerts have a 15-min minimum evaluation frequency on Consumption SKUs.
// We use them where a metric alert can't express the condition (error %,
// percentile latency, custom metrics from the DIS adapter).

// ----------------------------------------------------------------------------
//  Error rate > 1% over 5m  (P2)
//  Evaluated every 5m; fires when failed / total > 0.01 AND total > 100.
// ----------------------------------------------------------------------------

resource alertErrorRate 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'alert-${product}-${environmentName}-error-rate'
  location: location
  tags: tags
  properties: {
    displayName: 'API error rate > 1% (5m)'
    description: 'Error rate exceeded 1% over 5 min with non-trivial traffic'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    scopes: [ workspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
            AppRequests
            | where TimeGenerated > ago(5m)
            | summarize total = count(), failed = countif(Success == false)
            | extend error_rate = todouble(failed) / todouble(total)
            | where total > 100 and error_rate > 0.01
            | project error_rate
          '''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: true
    actions: {
      actionGroups: [ agP2.id ]
    }
  }
}

// ----------------------------------------------------------------------------
//  p95 latency > 500ms over 10m  (P2)
//  Authoritative version — metricAlert above is the fast-path.
// ----------------------------------------------------------------------------

resource alertP95Latency 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'alert-${product}-${environmentName}-p95-latency'
  location: location
  tags: tags
  properties: {
    displayName: 'API p95 latency > 500ms (10m)'
    description: '95th percentile request latency exceeded 500ms over 10 min'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT5M'
    windowSize: 'PT10M'
    scopes: [ workspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
            AppRequests
            | where TimeGenerated > ago(10m)
            | summarize p95 = percentile(DurationMs, 95) by OperationName
            | where p95 > 500
          '''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: true
    actions: {
      actionGroups: [ agP2.id ]
    }
  }
}

// ----------------------------------------------------------------------------
//  DIS circuit breaker open > 5m  (P1)
//  The DIS adapter emits a custom metric named `dis.circuit.state` with a
//  dimension `state = closed|open|half-open`. COMP-007 wires this.
// ----------------------------------------------------------------------------

resource alertDisCircuitOpen 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'alert-${product}-${environmentName}-dis-circuit-open'
  location: location
  tags: tags
  properties: {
    displayName: 'DIS circuit breaker open > 5m'
    description: 'DIS adapter circuit breaker has been open for more than 5 minutes — DIS integration is failing'
    severity: 1
    enabled: true
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    scopes: [ workspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
            AppMetrics
            | where TimeGenerated > ago(5m)
            | where Name == "dis.circuit.state"
            | extend state = tostring(Properties.state)
            | summarize openSeconds = countif(state == "open") * 60 by bin(TimeGenerated, 1m)
            | where openSeconds >= 60
            | summarize consecutive = count()
            | where consecutive >= 5
          '''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: false
    actions: {
      actionGroups: [ agP1.id ]
    }
  }
}

// ----------------------------------------------------------------------------
//  Log Analytics daily cap reached  (P2)
//  Covered operationally in docs/observability/quotas.md.
// ----------------------------------------------------------------------------

resource alertLawCap 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'alert-${product}-${environmentName}-law-cap'
  location: location
  tags: tags
  properties: {
    displayName: 'Log Analytics daily cap reached'
    description: 'Daily ingestion cap hit — telemetry is being dropped until UTC midnight'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT10M'
    windowSize: 'PT10M'
    scopes: [ workspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
            Operation
            | where TimeGenerated > ago(10m)
            | where OperationCategory == "DataCollection" and Detail has "Data Collection Stopped"
          '''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: true
    actions: {
      actionGroups: [ agP2.id ]
    }
  }
}

// ============================================================================
//  Availability test — ping /health/ready every 5m from 3 regions
//  Activated only when publicHealthHost is set (skip dev by default).
// ============================================================================

var webTestName = 'webtest-${product}-${environmentName}-health'
var availabilityAlertName = 'alert-${product}-${environmentName}-availability'

resource healthWebTest 'Microsoft.Insights/webtests@2022-06-15' = if (!empty(publicHealthHost)) {
  name: webTestName
  location: location
  tags: union(tags, {
    // Required tag: ties the webtest back to its App Insights component for
    // Portal rendering. The tag key has a specific format expected by AI.
    'hidden-link:${appInsightsId}': 'Resource'
  })
  kind: 'standard'
  properties: {
    SyntheticMonitorId: webTestName
    Name: '${product}-${environmentName}-health'
    Description: 'GET https://${publicHealthHost}/health/ready every 5m from 3 regions'
    Enabled: true
    Frequency: 300
    Timeout: 30
    Kind: 'standard'
    RetryEnabled: true
    Locations: [
      { Id: 'emea-nl-ams-azr' } // West Europe
      { Id: 'emea-se-sto-edge' } // North Europe
      { Id: 'emea-gb-db3-azr' }  // UK South
    ]
    Request: {
      RequestUrl: 'https://${publicHealthHost}/health/ready'
      HttpVerb: 'GET'
      ParseDependentRequests: false
      FollowRedirects: true
    }
    ValidationRules: {
      ExpectedHttpStatusCode: 200
      SSLCheck: true
      SSLCertRemainingLifetimeCheck: 14
    }
  }
}

resource availabilityAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = if (!empty(publicHealthHost)) {
  name: availabilityAlertName
  location: 'Global'
  tags: tags
  properties: {
    description: 'Health endpoint failed availability check from ≥ 2 regions'
    severity: 1
    enabled: true
    scopes: [
      healthWebTest.id
      appInsightsId
    ]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.WebtestLocationAvailabilityCriteria'
      webTestId: healthWebTest.id
      componentId: appInsightsId
      failedLocationCount: 2
    }
    autoMitigate: true
    actions: [
      { actionGroupId: agP1.id }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Outputs
// ----------------------------------------------------------------------------

output actionGroupP1Id string = agP1.id
output actionGroupP2Id string = agP2.id
output webTestId string = empty(publicHealthHost) ? '' : healthWebTest.id
