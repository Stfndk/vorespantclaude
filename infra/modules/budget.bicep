// ============================================================================
//  Reusable subscription-scope budget  (COMP-017 / TASK-001)
// ----------------------------------------------------------------------------
//  Emits a single Consumption Budget at subscription scope filtered to one
//  resource group or resource id. Two thresholds:
//    * 80% — Actual cost → Teams (Actionable notification)
//    * 100% — Forecasted cost → Teams + email to platform owner
//
//  Used for:
//    * crvorespantshared (ACR) — €100/month
//    * kv-vorespant-prod-we (Key Vault) — €25/month
//    * rg-vorespant-prod as a whole — tracked separately (monitoring.bicep)
// ============================================================================

targetScope = 'subscription'

@description('Budget name — must be unique in the subscription')
param budgetName string

@description('Monthly amount in EUR')
param amount int

@description('Start date — ISO 8601, must be the first day of a month')
param startDate string = '2026-05-01'

@description('Resource ids (full ARM paths) the budget is filtered to')
param resourceIds array = []

@description('Resource group names the budget is filtered to (alternative to resourceIds)')
param resourceGroups array = []

@description('Email contacts to notify at 100% forecast')
param notificationEmails array = [
  'stp@dansk-retursystem.dk'
]

var filterFromResources = !empty(resourceIds) ? {
  dimensions: {
    name: 'ResourceId'
    operator: 'In'
    values: resourceIds
  }
} : null

var filterFromRgs = !empty(resourceGroups) ? {
  dimensions: {
    name: 'ResourceGroupName'
    operator: 'In'
    values: resourceGroups
  }
} : null

resource budget 'Microsoft.Consumption/budgets@2023-05-01' = {
  name: budgetName
  properties: {
    amount: amount
    category: 'Cost'
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: startDate
    }
    filter: !empty(resourceIds) ? filterFromResources : filterFromRgs
    notifications: {
      actualEightyPct: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: notificationEmails
      }
      forecastHundredPct: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: notificationEmails
      }
    }
  }
}

output budgetId string = budget.id
