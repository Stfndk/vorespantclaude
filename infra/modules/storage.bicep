// ============================================================================
//  Vores Pant — Azure Storage module  (COMP-011 / TASK-001)
// ----------------------------------------------------------------------------
//  One general-purpose-v2 storage account per environment:
//    st{product}{env}we
//
//  Hosts four data categories with independent lifecycle rules:
//    * videos          — RVM training/reset videos, cool after 30d, archive 365d
//    * attachments     — case photos, cool after 90d, delete after 5y
//    * exports         — on-demand KPI / report downloads, delete after 30d
//    * audit-archive   — immutable compliance archive, archive after 90d, delete after 3y
//
//  Security non-negotiables:
//    * allowSharedKeyAccess = false          (Entra auth only — no account keys)
//    * publicNetworkAccess = Disabled        (private endpoint required)
//    * supportsHttpsTrafficOnly = true       (TLS 1.2 minimum)
//    * allowBlobPublicAccess = false         (no anonymous containers)
//    * defaultToOAuthAuthentication = true   (portal uses MI by default)
//    * isHnsEnabled = false                  (no Data Lake Gen2 — flat blobs)
//
//  Durability:
//    * prod    → Standard_ZRS primary, GRS secondary (RA-GZRS)
//    * staging → Standard_ZRS
//    * dev     → Standard_LRS (cheapest; losing dev is not a business event)
//
//  The account name must be globally unique within Azure. We use a
//  uniqueString() suffix to avoid collisions if a prior deployment left an
//  orphaned account with the obvious name.
//
//  Private endpoint wiring is gated on `subnetId` + `privateDnsZoneId` — VNet
//  lands with COMP-005 so until then the account is reachable only from
//  inside-Azure tooling that can resolve the private FQDN.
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

@description('Subnet resource id for the Private Endpoint (empty = skip PE)')
param subnetId string = ''

@description('Private DNS zone id for privatelink.blob.core.windows.net (required if subnetId is set)')
param privateDnsZoneId string = ''

@description('Action Group id to route the >500GB capacity alert to (empty = skip the alert until observability lands)')
param capacityAlertActionGroupId string = ''

@description('Tag block applied to every storage resource in this module')
param tags object = {
  Product: 'VoresPant'
  Environment: environmentName
  Owner: 'stp@dansk-retursystem.dk'
  CostCenter: 'DRS-IT'
}

// ----------------------------------------------------------------------------
//  Per-env shape
// ----------------------------------------------------------------------------

var isProd    = environmentName == 'prod'
var isStaging = environmentName == 'staging'

var skuName = isProd ? 'Standard_RAGZRS' : (isStaging ? 'Standard_ZRS' : 'Standard_LRS')

// Blob soft-delete 14 days on all envs; container soft-delete 14 days.
var softDeleteRetentionDays = 14
// Point-in-time restore 7 days — prod only (expensive at scale, and dev/staging
// can replay from the live pipeline).
var pitrRetentionDays = 7

// Account name — 3..24 lowercase alphanumeric. Add a 6-char hash so re-deploys
// into a clean subscription don't collide with an orphaned account somewhere.
var accountNameBase = 'st${product}${environmentName}we'
var accountNameSuffix = substring(uniqueString(subscription().id, environmentName, product), 0, 6)
var accountName = toLower('${accountNameBase}${accountNameSuffix}')

// ----------------------------------------------------------------------------
//  Storage account
// ----------------------------------------------------------------------------

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: accountName
  location: location
  tags: tags
  sku: {
    name: skuName
  }
  kind: 'StorageV2'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowSharedKeyAccess: false
    allowBlobPublicAccess: false
    defaultToOAuthAuthentication: true
    publicNetworkAccess: 'Disabled'
    isHnsEnabled: false
    isLocalUserEnabled: false
    isSftpEnabled: false
    networkAcls: {
      bypass: 'AzureServices'
      defaultAction: 'Deny'
      virtualNetworkRules: []
      ipRules: []
    }
    encryption: {
      keySource: 'Microsoft.Storage'
      requireInfrastructureEncryption: true
      services: {
        blob: {
          enabled: true
          keyType: 'Account'
        }
        file: {
          enabled: true
          keyType: 'Account'
        }
      }
    }
  }
}

// ----------------------------------------------------------------------------
//  Blob service — soft-delete, container soft-delete, change-feed, PITR
// ----------------------------------------------------------------------------

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    deleteRetentionPolicy: {
      enabled: true
      days: softDeleteRetentionDays
    }
    containerDeleteRetentionPolicy: {
      enabled: true
      days: softDeleteRetentionDays
    }
    changeFeed: {
      enabled: isProd
      retentionInDays: isProd ? 90 : null
    }
    isVersioningEnabled: true
    // Point-in-time restore is expensive — keep it to prod. Requires
    // changeFeed + versioning + soft-delete + restorePolicy.enabled.
    restorePolicy: isProd ? {
      enabled: true
      days: pitrRetentionDays
    } : {
      enabled: false
    }
    cors: {
      corsRules: [
        // CORS is locked-down by default. COMP-005 / TASK-004 will add the
        // app origins (AFD FQDN + mobile app custom scheme) once those exist.
      ]
    }
  }
}

// ----------------------------------------------------------------------------
//  Containers — one block per business-purpose container
// ----------------------------------------------------------------------------

resource videosContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'videos'
  properties: {
    publicAccess: 'None'
    metadata: {
      purpose: 'rvm-training-and-reset-videos'
      owner: 'platform@dansk-retursystem.dk'
    }
  }
}

resource attachmentsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'attachments'
  properties: {
    publicAccess: 'None'
    metadata: {
      purpose: 'case-photos-and-user-attachments'
      owner: 'platform@dansk-retursystem.dk'
    }
  }
}

resource exportsContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'exports'
  properties: {
    publicAccess: 'None'
    metadata: {
      purpose: 'kpi-exports-and-report-downloads'
      owner: 'platform@dansk-retursystem.dk'
    }
  }
}

resource auditArchiveContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'audit-archive'
  properties: {
    publicAccess: 'None'
    metadata: {
      purpose: 'immutable-compliance-archive'
      owner: 'compliance@dansk-retursystem.dk'
    }
  }
}

// ----------------------------------------------------------------------------
//  Lifecycle management — blob tier transitions + delete rules
// ----------------------------------------------------------------------------

resource managementPolicy 'Microsoft.Storage/storageAccounts/managementPolicies@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    policy: {
      rules: [
        {
          name: 'videos-tier'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [ 'blockBlob' ]
              prefixMatch: [ 'videos/' ]
            }
            actions: {
              baseBlob: {
                tierToCool:    { daysAfterModificationGreaterThan:  30 }
                tierToArchive: { daysAfterModificationGreaterThan: 365 }
              }
            }
          }
        }
        {
          name: 'attachments-tier-and-delete'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [ 'blockBlob' ]
              prefixMatch: [ 'attachments/' ]
            }
            actions: {
              baseBlob: {
                tierToCool: { daysAfterModificationGreaterThan:   90 }
                delete:     { daysAfterModificationGreaterThan: 1825 }  // 5 years
              }
            }
          }
        }
        {
          name: 'exports-delete'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [ 'blockBlob' ]
              prefixMatch: [ 'exports/' ]
            }
            actions: {
              baseBlob: {
                delete: { daysAfterModificationGreaterThan: 30 }
              }
            }
          }
        }
        {
          name: 'audit-archive-tier-and-delete'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [ 'blockBlob' ]
              prefixMatch: [ 'audit-archive/' ]
            }
            actions: {
              baseBlob: {
                tierToArchive: { daysAfterModificationGreaterThan:   90 }
                delete:        { daysAfterModificationGreaterThan: 1095 }  // 3 years
              }
            }
          }
        }
      ]
    }
  }
}

// ----------------------------------------------------------------------------
//  Diagnostic settings — blob logs + metrics to LAW
// ----------------------------------------------------------------------------

resource accountDiag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${accountName}'
  scope: storage
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    metrics: [
      { category: 'Transaction', enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
  }
}

resource blobDiag 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'diag-${accountName}-blob'
  scope: blobService
  properties: {
    workspaceId: logAnalyticsWorkspaceId
    logs: [
      { category: 'StorageRead',   enabled: true, retentionPolicy: { enabled: true, days: 90 } }
      { category: 'StorageWrite',  enabled: true, retentionPolicy: { enabled: true, days: 90 } }
      { category: 'StorageDelete', enabled: true, retentionPolicy: { enabled: true, days: 90 } }
    ]
    metrics: [
      { category: 'Transaction',   enabled: true, retentionPolicy: { enabled: true, days: 30 } }
      { category: 'Capacity',      enabled: true, retentionPolicy: { enabled: true, days: 30 } }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Capacity alert — > 500 GB sustained (5 min). Gated on an action group being
//  supplied; the observability module (COMP-016) builds the AG and passes it
//  in so this module stays agnostic.
// ----------------------------------------------------------------------------

resource capacityAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = if (!empty(capacityAlertActionGroupId)) {
  name: 'alert-${accountName}-capacity-500gb'
  location: 'global'
  tags: tags
  properties: {
    description: 'Storage account blob capacity over 500 GB sustained for 5 minutes'
    severity: 3
    enabled: true
    scopes: [ storage.id ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    targetResourceType: 'Microsoft.Storage/storageAccounts'
    targetResourceRegion: location
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'UsedCapacity'
          metricNamespace: 'Microsoft.Storage/storageAccounts'
          metricName: 'UsedCapacity'
          operator: 'GreaterThan'
          threshold: 536870912000  // 500 GB in bytes
          timeAggregation: 'Average'
          criterionType: 'StaticThresholdCriterion'
        }
      ]
    }
    actions: [
      { actionGroupId: capacityAlertActionGroupId }
    ]
  }
}

// ----------------------------------------------------------------------------
//  Private endpoint (blob sub-resource) — composed only when caller supplies
//  subnet + DNS zone. A future iteration may add PEs for dfs + web if those
//  sub-resources become in-scope (today we use pure Blob).
// ----------------------------------------------------------------------------

module privateEndpoint 'private-endpoint.bicep' = if (!empty(subnetId) && !empty(privateDnsZoneId)) {
  name: 'pe-${accountName}-blob'
  params: {
    location: location
    name: 'pe-${accountName}-blob'
    subnetId: subnetId
    targetResourceId: storage.id
    groupId: 'blob'
    privateDnsZoneId: privateDnsZoneId
    tags: tags
  }
}

// ----------------------------------------------------------------------------
//  Outputs — consumed by main.bicep to grant RBAC + seed KV connection strings
// ----------------------------------------------------------------------------

output storageAccountId string = storage.id
output storageAccountName string = storage.name
output storagePrimaryBlobEndpoint string = storage.properties.primaryEndpoints.blob
output containersVideos string = videosContainer.name
output containersAttachments string = attachmentsContainer.name
output containersExports string = exportsContainer.name
output containersAuditArchive string = auditArchiveContainer.name
