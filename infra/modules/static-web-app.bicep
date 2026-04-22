// ============================================================================
//  Vores Pant — Azure Static Web Apps module  (COMP-002 / TASK-008)
// ----------------------------------------------------------------------------
//  One Static Web Apps instance per environment fronts the Next.js portal.
//  Azure Front Door sits in front of the SWA defaultHostname and terminates
//  the custom domain app.vorespant.dk (prod only).
//
//  Enforced by this module:
//    * Standard SKU (required for app_settings, BYO custom domain via AFD,
//      and staging slots for PR previews).
//    * Built-in auth / authentication providers disabled — the portal does
//      MSAL on the client and we don't want SWA to short-circuit the flow.
//    * `skipGithubActionWorkflowGeneration: true` — we author the deploy
//      workflow ourselves under `.github/workflows/deploy.yml`; SWA must not
//      overwrite it.
//    * System-assigned managed identity so the static site can pull Sentry /
//      App Insights secrets from Key Vault during build-time if needed.
//    * App settings come from the caller (main.bicep reads secrets from the
//      env's Key Vault and passes them in). The module does not hard-code
//      any env vars — they are mapped through `appSettings` so we can slide
//      new ones in without touching this module.
//    * Diagnostic settings to the environment's Log Analytics workspace.
//
//  Naming: swa-{product}-{env}-we   (kebab-case, <= 40 chars, globally unique).
// ============================================================================

@description('Azure region — SWA Standard is available in westeurope.')
param location string = 'westeurope'

@description('Product short-name (e.g. "vorespant")')
param product string = 'vorespant'

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Log Analytics workspace id for diagnostic settings.')
param logAnalyticsWorkspaceId string = ''

@description('App settings block surfaced to the Next.js runtime. Keys like NEXT_PUBLIC_API_BASE, NEXT_PUBLIC_MSAL_CLIENT_ID, SENTRY_DSN.')
param appSettings object = {}

@description('Tag block applied to the Static Web Apps resource.')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
  Component: 'web-portal'
}

// ----------------------------------------------------------------------------
//  Naming
// ----------------------------------------------------------------------------

var siteName = 'swa-${product}-${environmentName}-we'

// ----------------------------------------------------------------------------
//  Static Web Apps resource
//
//  buildProperties is deliberately minimal — the GitHub Actions workflow
//  (Azure/static-web-apps-deploy@v1) drives the build. We only set
//  `skipGithubActionWorkflowGeneration` to stop Azure from trying to inject
//  a workflow file into the repo on provisioning.
// ----------------------------------------------------------------------------

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: siteName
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
    // The Next.js app lives under apps/web — the GH Action passes this via
    // inputs at deploy time; we still set it here so Azure's provisioning
    // metadata is accurate when someone opens the Portal.
    repositoryUrl: ''
    branch: ''
    stagingEnvironmentPolicy: 'Enabled'
    allowConfigFileUpdates: true
    provider: 'Custom'
    enterpriseGradeCdnStatus: 'Disabled'
    buildProperties: {
      skipGithubActionWorkflowGeneration: true
      appLocation: 'apps/web'
      apiLocation: ''
      outputLocation: '.next'
      appBuildCommand: 'pnpm --filter @vorespant/web build'
    }
  }
}

// ----------------------------------------------------------------------------
//  App settings (production slot)
//
//  Keys pushed here are visible to the Next.js runtime as process.env.*.
//  NEXT_PUBLIC_* is safe to expose to the browser; SENTRY_DSN is a DSN, not a
//  secret key, so it's fine to surface here too. Keep anything server-secret
//  out of this module — it should not be on the browser bundle anyway.
// ----------------------------------------------------------------------------

resource siteAppSettings 'Microsoft.Web/staticSites/config@2023-12-01' = if (!empty(appSettings)) {
  parent: staticWebApp
  name: 'appsettings'
  properties: appSettings
}

// ----------------------------------------------------------------------------
//  Built-in authentication — DISABLED.
//
//  SWA ships an auth facade at /.auth/* that can redirect unauthenticated
//  traffic through Entra ID / AAD B2C. We explicitly disable it because the
//  portal runs MSAL on the client (see COMP-002/TASK-002) and owns the sign-in
//  UX end-to-end. Leaving built-in auth on would bounce users through a
//  second login and break the MSAL redirect flow.
//
//  This is the documented gotcha in TASK-008.
// ----------------------------------------------------------------------------

resource siteAuthConfig 'Microsoft.Web/staticSites/config@2023-12-01' = {
  parent: staticWebApp
  name: 'functionappsettings'
  properties: {
    AUTH_ENABLED: 'false'
  }
}

// ----------------------------------------------------------------------------
//  Diagnostic settings
// ----------------------------------------------------------------------------

resource diag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = if (!empty(logAnalyticsWorkspaceId)) {
  name: 'diag-${siteName}'
  scope: staticWebApp
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: []
    metrics: [
      { category: 'AllMetrics', enabled: true, retentionPolicy: { enabled: false, days: 0 } }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Outputs — the env main.bicep pipes defaultHostname into frontdoor.bicep's
//  `webHostname` param so AFD can treat this SWA as its `web-{env}` origin.
// ----------------------------------------------------------------------------

output staticWebAppId string = staticWebApp.id
output staticWebAppName string = staticWebApp.name
output defaultHostname string = staticWebApp.properties.defaultHostname
output principalId string = staticWebApp.identity.principalId
@secure()
output deploymentTokenKeyVaultHint string = 'Seed this from the Azure Portal → Static Web App → Manage deployment token, then store as "Swa-DeploymentToken-${environmentName}" in the env Key Vault.'
