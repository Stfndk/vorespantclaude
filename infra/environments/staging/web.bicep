// ============================================================================
//  Vores Pant — Static Web Apps wrapper (staging)  —  COMP-002 / TASK-008
// ----------------------------------------------------------------------------
//  Staging mirrors prod's config as closely as possible so a clean promotion
//  is boring by design. What's different from dev:
//    * NEXT_PUBLIC_MSAL_CLIENT_ID points at the staging App Registration.
//    * NEXT_PUBLIC_API_BASE uses the staging AFD endpoint.
//    * SENTRY_DSN routes to the vorespant-web-staging project so prod alerts
//      aren't fouled by staging noise.
//    * NEXT_PUBLIC_ENVIRONMENT = 'staging' — the env badge in the TopBar goes
//      amber so testers can't mistake staging for prod.
// ============================================================================

@description('Azure region')
param location string = 'westeurope'

@description('Log Analytics workspace id from monitoring.bicep')
param logAnalyticsWorkspaceId string

@description('Front Door API hostname for staging (e.g. api-vorespant-staging-<hash>.z01.azurefd.net). Empty until deployEdge=true has provisioned AFD.')
param apiBaseUrl string = ''

@description('MSAL client id for the workforce-tenant App Registration (staging).')
param msalClientId string = '00000000-0000-0000-0000-000000000000'

@description('Sentry DSN for vorespant-web-staging (optional — empty = disabled).')
param sentryDsn string = ''

module web '../../modules/static-web-app.bicep' = {
  name: 'web-static-site'
  params: {
    location: location
    environmentName: 'staging'
    logAnalyticsWorkspaceId: logAnalyticsWorkspaceId
    appSettings: {
      NEXT_PUBLIC_API_BASE: empty(apiBaseUrl) ? '' : 'https://${apiBaseUrl}'
      NEXT_PUBLIC_MSAL_CLIENT_ID: msalClientId
      NEXT_PUBLIC_ENVIRONMENT: 'staging'
      SENTRY_DSN: sentryDsn
      SENTRY_ENVIRONMENT: 'staging'
    }
  }
}

output staticWebAppId string = web.outputs.staticWebAppId
output staticWebAppName string = web.outputs.staticWebAppName
output defaultHostname string = web.outputs.defaultHostname
output principalId string = web.outputs.principalId
