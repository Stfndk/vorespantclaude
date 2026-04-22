// ============================================================================
//  Vores Pant — SHARED environment entry point  (COMP-017 / TASK-001)
// ----------------------------------------------------------------------------
//  Provisions the single-tenant, cross-environment resources that cannot be
//  split per env:
//
//    * rg-vorespant-shared            — holds everything below
//    * crvorespantshared              — Premium ACR (geo-replicated to NEU)
//    * privatelink.azurecr.io         — Private DNS zone (linked to dev, staging, prod VNets)
//    * monthly budget                  — €100 EUR on the ACR resource
//    * CanNotDelete lock              — on the ACR resource
//
//  RBAC:
//    * AcrPull  → each Container App user-assigned identity (resolved at runtime
//                 by the caller pipeline; the MIs live in each env RG)
//    * AcrPush  → three GitHub Workload-Identity App Registrations
//                 (dev, staging, prod — object ids passed in as params)
//
//  Deployment:
//    az deployment sub create \
//      --name vorespant-shared-$(git rev-parse --short HEAD) \
//      --location westeurope \
//      --template-file infra/environments/shared/main.bicep \
//      --parameters @infra/environments/shared/main.parameters.json
// ============================================================================

targetScope = 'subscription'

@description('Primary Azure region')
param location string = 'westeurope'

@description('Geo-replication region — DR target for ACR')
param replicaLocation string = 'northeurope'

@description('Product short-name')
param product string = 'vorespant'

@description('Object (principal) ids of the three GitHub Workload-Identity App Registrations — granted AcrPush')
param githubWifPrincipalIds object = {
  dev: ''
  staging: ''
  prod: ''
}

@description('Resource ids of the VNets that need DNS resolution for privatelink.azurecr.io')
param linkedVnetIds array = []

@description('Monthly ACR cost cap (EUR). Triggers Teams alert at 80% actual and 100% forecast.')
param registryMonthlyBudgetEur int = 100

// ----------------------------------------------------------------------------
//  Resource group — shared scope (not tied to any single environment)
// ----------------------------------------------------------------------------

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${product}-shared'
  location: location
  tags: {
    Product: 'VoresPant'
    Scope: 'Shared'
    Owner: 'stp@dansk-retursystem.dk'
    CostCenter: 'DRS-IT'
  }
}

// ----------------------------------------------------------------------------
//  ACR — Premium, geo-replicated, private-endpoint-only
// ----------------------------------------------------------------------------

module acr '../../modules/acr.bicep' = {
  scope: rg
  name: 'acr'
  params: {
    location: location
    replicaLocation: replicaLocation
    product: product
    nameSuffix: 'shared'
    tags: {
      Product: 'VoresPant'
      Scope: 'Shared'
      Owner: 'stp@dansk-retursystem.dk'
      CostCenter: 'DRS-IT'
    }
  }
}

// ----------------------------------------------------------------------------
//  Private DNS Zone — privatelink.azurecr.io, linked to all three spoke VNets
// ----------------------------------------------------------------------------

module acrDns 'shared-dns.bicep' = {
  scope: rg
  name: 'acr-dns'
  params: {
    zoneName: 'privatelink.azurecr.io'
    linkedVnetIds: linkedVnetIds
  }
}

// ----------------------------------------------------------------------------
//  RBAC — AcrPush for the three GitHub WIF principals
// ----------------------------------------------------------------------------

// Role definition: AcrPush — 8311e382-0749-4cb8-b61a-304f252e45ec
var acrPushRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '8311e382-0749-4cb8-b61a-304f252e45ec')

module rbacDev '../../modules/role-assignment.bicep' = if (!empty(githubWifPrincipalIds.dev)) {
  scope: rg
  name: 'rbac-acrpush-dev'
  params: {
    scopeResourceId: acr.outputs.registryId
    principalId: githubWifPrincipalIds.dev
    principalType: 'ServicePrincipal'
    roleDefinitionId: acrPushRoleId
    roleName: 'AcrPush-github-dev'
  }
}

module rbacStaging '../../modules/role-assignment.bicep' = if (!empty(githubWifPrincipalIds.staging)) {
  scope: rg
  name: 'rbac-acrpush-staging'
  params: {
    scopeResourceId: acr.outputs.registryId
    principalId: githubWifPrincipalIds.staging
    principalType: 'ServicePrincipal'
    roleDefinitionId: acrPushRoleId
    roleName: 'AcrPush-github-staging'
  }
}

module rbacProd '../../modules/role-assignment.bicep' = if (!empty(githubWifPrincipalIds.prod)) {
  scope: rg
  name: 'rbac-acrpush-prod'
  params: {
    scopeResourceId: acr.outputs.registryId
    principalId: githubWifPrincipalIds.prod
    principalType: 'ServicePrincipal'
    roleDefinitionId: acrPushRoleId
    roleName: 'AcrPush-github-prod'
  }
}

// ----------------------------------------------------------------------------
//  CanNotDelete lock on the ACR — the registry outlives all environments
// ----------------------------------------------------------------------------
//  Locks are scope-typed in Bicep, so they must be declared inline against the
//  target resource. We nest the lock inside a sub-module so we can reference
//  the ACR resource symbol in the same template.
// ----------------------------------------------------------------------------

module acrLock 'shared-locks.bicep' = {
  scope: rg
  name: 'acr-lock'
  params: {
    registryName: acr.outputs.registryName
  }
}

// ----------------------------------------------------------------------------
//  Budget — €100/month on the ACR resource
// ----------------------------------------------------------------------------

module acrBudget '../../modules/budget.bicep' = {
  name: 'acr-budget'
  params: {
    budgetName: 'bgt-${product}-acr-monthly'
    amount: registryMonthlyBudgetEur
    startDate: '2026-05-01'
    resourceIds: [ acr.outputs.registryId ]
    notificationEmails: [ 'stp@dansk-retursystem.dk' ]
  }
}

output registryId string = acr.outputs.registryId
output registryLoginServer string = acr.outputs.loginServer
output sharedResourceGroup string = rg.name
output privateDnsZoneId string = acrDns.outputs.zoneId
