// ============================================================================
//  Vores Pant — Static Web Apps wrapper (prod)  —  COMP-002 / TASK-008
// ----------------------------------------------------------------------------
//  Production portal. Differences from staging:
//    * NEXT_PUBLIC_API_BASE points at https://api.vorespant.dk — the custom
//      domain that AFD terminates. The web portal talks API-through-AFD
//      even though AFD already fronts the portal itself, because the
//      /api/proxy routes in the Next.js server hit the api host directly,
//      not the app host.
//    * NEXT_PUBLIC_MSAL_CLIENT_ID is the prod workforce-tenant App
//      Registration. Rotating this requires a staged rollout — never push
//      a new client id through a single PR, see
//      docs/deployment/web-portal.md.
//    * NEXT_PUBLIC_ENVIRONMENT is unset (defaults to 'production' in-app)
//      so the env badge is hidden entirely in prod.
//    * stagingEnvironmentPolicy is still Enabled: production still uses
//      preview slots for approved changes, but the preview branches are
//      short-lived and we never open preview slots to the public Front Door.
// ============================================================================

@description('Azure region')
param location string = 'westeurope'

@description('Log Analytics workspace id from monitoring.bicep')
param logAnalyticsWorkspaceId string

@description('Public API hostname for prod (api.vorespant.dk behind AFD).')
param apiBaseUrl string = 'api.vorespant.dk'

@description('MSAL client id for the workforce-tenant App Registration (prod).')
param msalClientId string = '00000000-0000-0000-0000-000000000000'

@description('Sentry DSN for vorespant-web-prod.')
param sentryDsn string = ''

module web '../../modules/static-web-app.bicep' = {
  name: 'web-static-site'
  params: {
    location: location
    environmentName: 'prod'
    logAnalyticsWorkspaceId: logAnalyticsWorkspaceId
    appSettings: {
      NEXT_PUBLIC_API_BASE: 'https://${apiBaseUrl}'
      NEXT_PUBLIC_MSAL_CLIENT_ID: msalClientId
      NEXT_PUBLIC_ENVIRONMENT: 'production'
      SENTRY_DSN: sentryDsn
      SENTRY_ENVIRONMENT: 'production'
    }
  }
}

output staticWebAppId string = web.outputs.staticWebAppId
output staticWebAppName string = web.outputs.staticWebAppName
output defaultHostname string = web.outputs.defaultHostname
output principalId string = web.outputs.principalId
