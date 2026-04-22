// ============================================================================
//  Vores Pant — Observability Workbooks  (COMP-016 / TASK-002)
// ----------------------------------------------------------------------------
//  Two workbooks, both shared at subscription scope so anyone with reader
//  access to the App Insights component can open them:
//
//    Vores Pant — Ops             → golden signals + DB / Redis / DIS / DLQ panels
//    Vores Pant — Per-Service     → drill-down by Container App name
//
//  The serialisedData field is a JSON string of the workbook template. Azure
//  expects an ARM-style `items[]` array with `type = 1/3/9` (text/query/metric).
//  We keep the body compact — extend panels as incidents reveal blind spots.
// ============================================================================

@description('Azure region')
param location string

@description('Product short-name')
param product string

@description('Environment short-name')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Log Analytics workspace resource id — default data source for every query panel')
param workspaceId string

@description('Application Insights component resource id — metric panels scope here')
param appInsightsId string

@description('Tag block')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// Deterministic GUIDs so redeploys don't produce duplicate workbooks in the
// Portal library.
var opsWorkbookId = guid(resourceGroup().id, product, environmentName, 'workbook-ops')
var perServiceWorkbookId = guid(resourceGroup().id, product, environmentName, 'workbook-per-service')

// ----------------------------------------------------------------------------
//  Workbook: Vores Pant — Ops
// ----------------------------------------------------------------------------

var opsWorkbookPayload = {
  version: 'Notebook/1.0'
  items: [
    {
      type: 1
      content: {
        json: '# Vores Pant — Ops\n\nGolden signals across all services. Filter by service using the parameter above.\n\n**SLOs:** p95 < 500ms, error rate < 1%, availability > 99.5%'
      }
    }
    {
      type: 9
      content: {
        version: 'KqlParameterItem/1.0'
        parameters: [
          {
            id: 'timeRange'
            version: 'KqlParameterItem/1.0'
            name: 'TimeRange'
            type: 4
            value: { durationMs: 3600000 }
            typeSettings: {
              selectableValues: [
                { durationMs: 900000 }
                { durationMs: 3600000 }
                { durationMs: 14400000 }
                { durationMs: 86400000 }
                { durationMs: 604800000 }
              ]
            }
          }
          {
            id: 'service'
            version: 'KqlParameterItem/1.0'
            name: 'Service'
            type: 2
            query: 'AppRequests | where TimeGenerated > ago(1d) | distinct AppRoleName | order by AppRoleName asc'
            crossComponentResources: [ appInsightsId ]
            typeSettings: { additionalResourceOptions: [ 'value::all' ] }
            value: 'value::all'
          }
        ]
      }
      name: 'parameters'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppRequests | where "{Service}" == "*" or AppRoleName in ({Service}) | summarize rps = count() / (toscalar(range x from 1 to 1 step 1 | extend y = {TimeRange:duration}/1s) * 1.0) by bin(TimeGenerated, 1m)'
        size: 0
        title: 'Request rate (req/sec)'
        timeContext: { durationMs: 0 }
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'timechart'
      }
      name: 'rps'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppRequests | where "{Service}" == "*" or AppRoleName in ({Service}) | summarize total = count(), failed = countif(Success == false) by bin(TimeGenerated, 5m) | extend error_rate_pct = (todouble(failed) / todouble(total)) * 100.0 | project TimeGenerated, error_rate_pct'
        size: 0
        title: 'Error rate (%)'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'timechart'
      }
      name: 'errorRate'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppRequests | where "{Service}" == "*" or AppRoleName in ({Service}) | summarize p50 = percentile(DurationMs, 50), p95 = percentile(DurationMs, 95), p99 = percentile(DurationMs, 99) by bin(TimeGenerated, 5m)'
        size: 0
        title: 'Latency percentiles (ms)'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'timechart'
      }
      name: 'latency'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppDependencies | where "{Service}" == "*" or AppRoleName in ({Service}) | summarize count() by Type, Success | order by Type asc'
        size: 0
        title: 'Dependencies — call counts by type'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'barchart'
      }
      name: 'dependencies'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppMetrics | where Name == "dis.circuit.state" | extend state = tostring(Properties.state) | summarize by bin(TimeGenerated, 1m), state | order by TimeGenerated asc'
        size: 0
        title: 'DIS circuit breaker state (closed / half-open / open)'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'timechart'
      }
      name: 'disCircuit'
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppExceptions | where "{Service}" == "*" or AppRoleName in ({Service}) | summarize count() by ExceptionType, bin(TimeGenerated, 15m) | order by TimeGenerated desc'
        size: 0
        title: 'Top exception types'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'areachart'
      }
      name: 'exceptions'
    }
  ]
  fallbackResourceIds: [ appInsightsId ]
  '$schema': 'https://github.com/Microsoft/Application-Insights-Workbooks/blob/master/schema/workbook.json'
}

resource opsWorkbook 'Microsoft.Insights/workbooks@2023-06-01' = {
  name: opsWorkbookId
  location: location
  kind: 'shared'
  tags: tags
  properties: {
    displayName: 'Vores Pant — Ops (${environmentName})'
    serializedData: string(opsWorkbookPayload)
    category: 'workbook'
    sourceId: appInsightsId
    version: '1.0'
  }
}

// ----------------------------------------------------------------------------
//  Workbook: Vores Pant — Per-Service
//  Smaller workbook for drill-down when Ops has shown something is off.
// ----------------------------------------------------------------------------

var perServicePayload = {
  version: 'Notebook/1.0'
  items: [
    {
      type: 1
      content: {
        json: '# Vores Pant — Per-Service Drill-Down\n\nPick a Container App to inspect its traces, dependencies, exceptions and resource usage.'
      }
    }
    {
      type: 9
      content: {
        version: 'KqlParameterItem/1.0'
        parameters: [
          {
            id: 'timeRange'
            version: 'KqlParameterItem/1.0'
            name: 'TimeRange'
            type: 4
            value: { durationMs: 3600000 }
          }
          {
            id: 'service'
            version: 'KqlParameterItem/1.0'
            name: 'Service'
            type: 2
            query: 'AppRequests | where TimeGenerated > ago(1d) | distinct AppRoleName | order by AppRoleName asc'
            crossComponentResources: [ appInsightsId ]
            value: 'vorespant-api'
          }
        ]
      }
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppTraces | where AppRoleName == "{Service}" and SeverityLevel >= 2 | project TimeGenerated, SeverityLevel, Message, OperationName, Properties | order by TimeGenerated desc | take 200'
        size: 0
        title: 'Warnings + errors (last 200)'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'table'
      }
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'ContainerAppConsoleLogs_CL | where ContainerAppName_s contains "{Service}" | project TimeGenerated, RevisionName_s, ContainerName_s, Log_s | order by TimeGenerated desc | take 200'
        size: 0
        title: 'Container App stdout/stderr (last 200)'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'table'
      }
    }
    {
      type: 3
      content: {
        version: 'KqlItem/1.0'
        query: 'AppDependencies | where AppRoleName == "{Service}" | summarize count(), p95 = percentile(DurationMs, 95) by Target, Type | order by count_ desc'
        size: 0
        title: 'Outbound dependencies — volume + p95 latency'
        queryType: 0
        resourceType: 'microsoft.operationalinsights/workspaces'
        crossComponentResources: [ workspaceId ]
        visualization: 'table'
      }
    }
  ]
  fallbackResourceIds: [ appInsightsId ]
  '$schema': 'https://github.com/Microsoft/Application-Insights-Workbooks/blob/master/schema/workbook.json'
}

resource perServiceWorkbook 'Microsoft.Insights/workbooks@2023-06-01' = {
  name: perServiceWorkbookId
  location: location
  kind: 'shared'
  tags: tags
  properties: {
    displayName: 'Vores Pant — Per-Service (${environmentName})'
    serializedData: string(perServicePayload)
    category: 'workbook'
    sourceId: appInsightsId
    version: '1.0'
  }
}

output opsWorkbookId string = opsWorkbook.id
output perServiceWorkbookId string = perServiceWorkbook.id
