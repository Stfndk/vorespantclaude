# Azure Storage — Vores Pant

Vores Pant uses **one Azure Storage (StorageV2) account per environment** to host
four independent business-purpose containers. The account is the single
blob-durability surface for the platform: anything that does not belong in the
relational store goes here.

## Per-environment footprint

| Environment | Account name pattern                  | SKU               | Primary region | Secondary region    | PITR   | Change feed | Notes                                        |
|-------------|----------------------------------------|-------------------|----------------|---------------------|--------|-------------|----------------------------------------------|
| dev         | `stvorespantdevwe<hash6>`              | `Standard_LRS`    | West Europe    | — (none)            | ❌      | ❌           | Cheapest — dev is disposable                 |
| staging     | `stvorespantstagingwe<hash6>`          | `Standard_ZRS`    | West Europe    | 3-zone inside WE    | ❌      | ❌           | Zone-redundant rehearsal surface             |
| prod        | `stvorespantprodwe<hash6>`             | `Standard_RAGZRS` | West Europe    | North Europe (RA-S) | ✅ 7d   | ✅ 90d       | Geo-replicated read-access secondary         |

The `<hash6>` suffix is the first six characters of
`uniqueString(subscription().id, environmentName, product)`. It guarantees
global uniqueness if a prior deployment left an orphaned account under the
obvious name — we would otherwise fail redeployment into a clean subscription.

## Containers & lifecycle rules

All four containers are created at `blobService/default` with
`publicAccess: None` and explicit metadata tags (`purpose`, `owner`).

| Container        | Purpose                               | Tier-to-cool       | Tier-to-archive    | Delete             | Owner                         |
|------------------|----------------------------------------|--------------------|--------------------|--------------------|-------------------------------|
| `videos`         | RVM training + reset videos            | `+30 days`         | `+365 days`        | Manual only        | `platform@dansk-retursystem.dk` |
| `attachments`    | Case photos + user-uploaded attachments | `+90 days`         | —                  | `+1825 days` (5y)  | `platform@dansk-retursystem.dk` |
| `exports`        | On-demand KPI exports + report downloads | —                  | —                  | `+30 days`         | `platform@dansk-retursystem.dk` |
| `audit-archive`  | Immutable compliance archive           | —                  | `+90 days`         | `+1095 days` (3y)  | `compliance@dansk-retursystem.dk` |

The lifecycle rules are expressed in `managementPolicy` at the *account* level
(not the container level) and filter by `prefixMatch` on the blob path
(`videos/`, `attachments/`, `exports/`, `audit-archive/`). Rules act on
`daysAfterModificationGreaterThan` — callers who want TTL semantics should
write a blob once and never re-write it, or use a separate container.

## Security posture

| Setting                           | Value       | Why                                                           |
|-----------------------------------|-------------|---------------------------------------------------------------|
| `allowSharedKeyAccess`            | `false`     | Entra auth only — no account-key secrets anywhere             |
| `defaultToOAuthAuthentication`    | `true`      | Azure Portal and `az storage` default to MI                   |
| `publicNetworkAccess`             | `Disabled`  | Reachable only via PE (or `AzureServices` bypass)             |
| `networkAcls.defaultAction`       | `Deny`      | Even with `Disabled`, belt-and-braces                         |
| `supportsHttpsTrafficOnly`        | `true`      | TLS 1.2+ only                                                 |
| `minimumTlsVersion`               | `TLS1_2`    | Matches company Data & Storage standard                       |
| `allowBlobPublicAccess`           | `false`     | No anonymous containers under any circumstances               |
| `isHnsEnabled`                    | `false`     | Flat namespace — Data Lake semantics are not in scope         |
| `isLocalUserEnabled`              | `false`     | No SFTP / local users                                         |
| `isSftpEnabled`                   | `false`     | Same                                                          |
| `requireInfrastructureEncryption` | `true`      | Double-encryption at rest (platform-managed keys)             |

### Data protection

* Blob soft-delete: **14 days** (all environments)
* Container soft-delete: **14 days** (all environments)
* Blob versioning: **enabled** (all environments)
* Change feed: **prod only** (90-day retention) — feeds audit + DR restore
* Point-in-time restore: **prod only** (7-day window)

Versioning + change-feed + PITR is a production-only combo because PITR carries
non-trivial cost at scale. In dev/staging we can rebuild state from the
operational pipeline; in prod we need byte-level recovery from a disk-corruption
or accidental-delete scenario inside the retention window.

## Access model — User Delegation SAS, not account keys

Services **never** hold an account key. Every upload/download flow uses one of:

1. **Managed Identity direct** — first preference. The service calls the Blob
   SDK authenticated with its Managed Identity. Works for all server-side
   upload/download operations.
2. **User Delegation SAS** — for flows that need to hand a short-lived,
   scoped URL to a browser or mobile client. The service obtains a user
   delegation key via MI (`GetUserDelegationKey`), signs a SAS with it, and
   returns the URL. Never longer than 15 minutes by default.

Account SAS (signed with account key) is prohibited. COMP-011 TASK-002 will
land a shared `BlobSasFactory` helper in `Vorespant.Storage` that encodes
the User Delegation SAS recipe and the 15-minute default.

### RBAC roles granted

| Principal                          | Role                                     | Scope                 |
|------------------------------------|------------------------------------------|-----------------------|
| GitHub WIF app reg (pipeline)      | `Storage Blob Data Contributor`          | Storage account       |
| Container Apps Managed Identities  | `Storage Blob Data Contributor`          | Storage account       |
| SRE break-glass group              | `Storage Blob Data Owner`                | Storage account       |

RBAC assignments are wired in the per-env `main.bicep` once COMP-014 lands.
For now, provisioning a new storage account grants no blob access to anyone
except the deployer.

## Diagnostics & alerts

Two diagnostic-settings resources forward logs + metrics to the environment's
Log Analytics workspace:

* `diag-<accountName>` on the storage account — `Transaction` metrics.
* `diag-<accountName>-blob` on the blob service — `StorageRead` / `StorageWrite`
  / `StorageDelete` logs, plus `Transaction` + `Capacity` metrics.

Retention: 90 days for logs, 30 days for metrics. Logs are queryable via KQL
in the workspace; dashboards sit in the observability workbook.

A static **capacity alert** at 500 GB sustained over 5 minutes is gated on
the `capacityAlertActionGroupId` parameter. The observability module
(COMP-016) passes in the env-specific action group; until that wiring lands
the alert is a no-op. This keeps the storage module agnostic of which
escalation path is in use.

## Private endpoint

Private Endpoint wiring is **gated on both `subnetId` + `privateDnsZoneId`
being supplied**. Until COMP-005 lands the VNet + `privatelink.blob.core.windows.net`
zone, `publicNetworkAccess: Disabled` means the account is reachable only from
Azure services with the `AzureServices` bypass — i.e., not from outside Azure
at all. This is strictly locked-down-by-default.

The PE is composed via the shared `private-endpoint.bicep` module (groupId
`blob`). If a future flow needs the `dfs` or `web` sub-resource, add a second
PE rather than widening this one.

## Consumer code patterns

Services consume storage through `Vorespant.Storage` (coming in TASK-002).
The sketch of the API:

```csharp
public interface IBlobStore
{
    // Server-side upload (service writes directly via its MI)
    Task<BlobHandle> UploadAsync(
        string container,
        string path,
        Stream content,
        string contentType,
        CancellationToken ct = default);

    // Mint a short-lived download URL for a browser/mobile client
    Task<Uri> CreateDownloadUrlAsync(
        string container,
        string path,
        TimeSpan ttl,
        CancellationToken ct = default);

    // Mint a short-lived upload URL (User Delegation SAS, write-only)
    Task<Uri> CreateUploadUrlAsync(
        string container,
        string path,
        TimeSpan ttl,
        string contentType,
        CancellationToken ct = default);
}
```

All paths are relative — the container name is a first-class argument, not
part of the key. This makes it trivial to reason about which lifecycle rule a
given blob is subject to.

## Naming conventions

Keys inside a container follow `{aggregate}/{aggregate-id}/{purpose}/{filename}`:

```
attachments/visit/a6f.../photo-front.jpg
attachments/visit/a6f.../photo-back.jpg
exports/kpi/2026/04/daily-pickups.csv
audit-archive/year=2026/month=04/store=123/visits.jsonl
videos/training/reset-sku-47.mp4
```

Filenames must be idempotent — retrying an upload must produce the same key.
The outbox pattern (COMP-012 TASK-002) and the file-upload service rely on
this to make uploads safely repeatable.

## Runbooks

* **Restoring a blob** — walk the versioning history, then either `az storage blob restore`
  on a soft-deleted blob, or use PITR (prod only) to a specific timestamp.
* **Resurrecting a soft-deleted container** — `az storage container restore` within the
  14-day window.
* **Rotating credentials** — N/A; we have no credentials to rotate. RBAC is
  rotated with MI principal rotation.

## References

* [ADR-009: Storage account per environment over per-container accounts](../adr/ADR-009-storage-account-per-env.md) *(written in TASK-002)*
* [Data & Storage standard](../../../requirements-workspace/implementation/standards/coding-conventions.md)
* [`infra/modules/storage.bicep`](../../infra/modules/storage.bicep)
