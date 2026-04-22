// ============================================================================
//  Vores Pant — Static Web Apps wrapper (dev)  —  COMP-002 / TASK-008
// ----------------------------------------------------------------------------
//  Thin env-specific wrapper around infra/modules/static-web-app.bicep. The
//  point of this file is to own the dev-specific app_settings block so
//  main.bicep stays readable and the generic module stays env-agnostic.
//
//  Dev-specific choices:
//    * NEXT_PUBLIC_API_BASE points at the dev Front Door API endpoint via
//      the Azure-assigned hostname (no custom domain in non-prod).
//    * NEXT_PUBLIC_MSAL_CLIENT_ID hard-codes the dev workforce-tenant client
//      id from COMP-013-014 TASK-002. If you rotate the App Registration,
//      update this parameter default — do not hard-code it in the module.
//    * SENTRY_DSN points at the vorespant-web-dev Sentry project.
//    * NEXT_PUBLIC_ENVIRONMENT = 'dev' so the portal surfaces the env
//      badge in the TopBar (COMP-002/TASK-003).
//    * stagingEnvironmentPolicy stays Enabled — dev gets PR preview slots
//      for visual-regression review.
// ============================================================================

@description('Azure region')
param location string = 'westeurope'

@description('Log Analytics workspace id from monitoring.bicep')
param logAnalyticsWorkspaceId string

@description('Front Door API hostname for dev (e.g. api-vorespant-dev-<hash>.z01.azurefd.net). Empty until deployEdge=true has provisioned AFD.')
param apiBaseUrl string = ''

@description('MSAL client id for the workforce-tenant App Registration (dev).')
param msalClientId string = '00000000-0000-0000-0000-000000000000'

@description('Sentry DSN for vorespant-web-dev (optional — empty = disabled).')
param sentryDsn string = ''

module web '../../modules/static-web-app.bicep' = {
  name: 'web-static-site'
  params: {
    location: location
    environmentName: 'dev'
    logAnalyticsWorkspaceId: logAnalyticsWorkspaceId
    appSettings: {
      NEXT_PUBLIC_API_BASE: empty(apiBaseUrl) ? '' : 'https://${apiBaseUrl}'
      NEXT_PUBLIC_MSAL_CLIENT_ID: msalClientId
      NEXT_PUBLIC_ENVIRONMENT: 'dev'
      SENTRY_DSN: sentryDsn
      SENTRY_ENVIRONMENT: 'dev'
    }
  }
}

output staticWebAppId string = web.outputs.staticWebAppId
output staticWebAppName string = web.outputs.staticWebAppName
output defaultHostname string = web.outputs.defaultHostname
output principalId string = web.outputs.principalId
