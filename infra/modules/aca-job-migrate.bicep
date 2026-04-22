// ============================================================================
//  Vores Pant — Container Apps Job: DbUp migration runner  (COMP-009 / TASK-002)
// ----------------------------------------------------------------------------
//  Provisions `vorespant-migrate-{env}-we`, an Azure Container Apps Job that
//  runs the DbUp SQL migration image (built from db/runner/ + db/migrations/)
//  ahead of every API rollout.
//
//  Trigger model: manual. The deploy.yml workflow calls
//
//      az containerapp job start --name vorespant-migrate-{env}-we --resource-group rg-vorespant-{env}
//
//  then polls for success before the API container-app update proceeds. If the
//  job exits non-zero or times out the workflow fails and the API is not
//  rolled to the new image tag — the DB and API always move together.
//
//  Auth posture
//  ------------
//  The job runs under a user-assigned MI (same one the API uses) which has:
//    * Key Vault Secrets User on the product vault           (from keyvault RBAC)
//    * AAD login in the SQL database as a member of the admin group
//      (membership managed outside this template — Entra group + SQL DDL)
//  The runner reads SQL_CONNECTION from Key Vault via a secret reference,
//  then DefaultAzureCredential picks up the MI to obtain a
//  database.windows.net access token. No SQL logins ever.
//
//  Consumers:
//    * environments/dev/main.bicep
//    * environments/staging/main.bicep
//    * environments/prod/main.bicep
// ============================================================================

@description('Azure region (must match the ACA environment region)')
param location string

@description('Product short-name — used in resource naming (e.g. "vorespant")')
param product string

@description('Environment short-name (dev | staging | prod)')
@allowed([ 'dev', 'staging', 'prod' ])
param environmentName string

@description('Existing Container Apps environment resource id')
param containerAppsEnvironmentId string

@description('Full ACR image reference, e.g. crvorespantshared.azurecr.io/vorespant-migrate:{tag}')
param image string

@description('Resource id of the user-assigned managed identity the job runs under (same MI as the API)')
param userAssignedIdentityId string

@description('ACR pull identity — typically the same as userAssignedIdentityId')
param registryIdentityId string

@description('ACR login server (e.g. crvorespantshared.azurecr.io)')
param registryServer string

@description('Key Vault resource uri prefix for secret references, e.g. https://kv-vorespant-prod.vault.azure.net')
param keyVaultUri string

@description('Name of the Key Vault secret holding the SQL connection string (AAD-token auth in the runner)')
param sqlConnectionSecretName string = 'Sql-ConnectionString'

@description('Maximum wall-clock runtime in seconds before ACA terminates the run as failed')
@minValue(60)
@maxValue(3600)
param replicaTimeoutSeconds int = 900

@description('Number of automatic retry attempts for a failed run (deploy.yml treats any non-zero exit as a hard failure, so keep this low)')
@minValue(0)
@maxValue(5)
param replicaRetryLimit int = 1

@description('CPU cores per replica — migrations are single-threaded so 0.5 is plenty')
param cpu string = '0.5'

@description('Memory per replica — DbUp + Serilog are light, 1Gi covers worst-case script size')
param memory string = '1Gi'

@description('Tag block applied to the Container Apps Job resource')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
  Component: 'COMP-009'
  Role: 'db-migration-runner'
}

// ----------------------------------------------------------------------------
//  Derived values
// ----------------------------------------------------------------------------

var resourceName = '${product}-migrate-${environmentName}-we'

// The runner's DefaultAzureCredential needs AZURE_CLIENT_ID to pick the right
// identity when multiple are assigned. ACA only assigns the one declared above
// but we still set the variable explicitly — it's cheap insurance if someone
// later attaches a second MI to the job.
var miClientIdLookup = reference(userAssignedIdentityId, '2023-01-31').clientId

// ----------------------------------------------------------------------------
//  Container Apps Job
// ----------------------------------------------------------------------------
//
//  triggerType: 'Manual' — deploy.yml is the only caller. We deliberately avoid
//  Scheduled triggers because the API image tag is the source of truth for
//  which schema version should be live; time-based triggers would decouple
//  that invariant.
//
//  replicaCompletionCount: 1 and parallelism: 1 — DbUp runs scripts inside a
//  single SqlConnection; running multiple replicas would race on the journal
//  table. Keep it single-threaded.
//
resource migrateJob 'Microsoft.App/jobs@2024-03-01' = {
  name: resourceName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${userAssignedIdentityId}': {}
    }
  }
  properties: {
    environmentId: containerAppsEnvironmentId
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: replicaTimeoutSeconds
      replicaRetryLimit: replicaRetryLimit
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
      secrets: [
        {
          name: 'sql-connection'
          keyVaultUrl: '${keyVaultUri}/secrets/${sqlConnectionSecretName}'
          identity: userAssignedIdentityId
        }
      ]
      registries: [
        {
          server: registryServer
          identity: registryIdentityId
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: image
          resources: {
            cpu: json(cpu)
            memory: memory
          }
          env: [
            {
              name: 'SQL_CONNECTION'
              secretRef: 'sql-connection'
            }
            {
              // DefaultAzureCredential honours this when an MI is assigned —
              // removes the "which identity?" ambiguity if we ever attach more.
              name: 'AZURE_CLIENT_ID'
              value: miClientIdLookup
            }
            {
              name: 'DOTNET_ENVIRONMENT'
              value: environmentName == 'prod' ? 'Production' : (environmentName == 'staging' ? 'Staging' : 'Development')
            }
            {
              name: 'Telemetry__Service'
              value: 'vorespant-migrate'
            }
          ]
        }
      ]
    }
  }
}

output jobName string = migrateJob.name
output jobId string = migrateJob.id
output jobPrincipalId string = userAssignedIdentityId
