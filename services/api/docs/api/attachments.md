# Case Attachments API (`/api/v1/cases/{id}/attachments`)

Photos and PDF logs bound to a service case — typically a picture of a jammed
bottle shot from the Sager tab, or a Tomra error printout dragged into the web
portal. The endpoints live inside the parent `/api/v1/cases` group, inherit its
authentication, and mirror its store-scoped authorisation model (caller must
own the case's store; DRS staff bypass).

## Upload flow

The API never sees the payload bytes. Uploads run as a three-call handshake:

1. **Issue upload URL** — client asks the API for a short-lived User Delegation
   SAS URL. The API validates declared size and content type, mints an
   `attachmentId`, and returns the URL plus the blob path to write to.
2. **Client PUTs the file** — the mobile/web client uploads the bytes directly
   to Azure Blob Storage against the SAS URL. No compute traversal.
3. **Confirm upload** — client calls back with the blob path. The API asks
   storage for the *actual* size and MIME, re-validates both, and writes the
   row to `rvm.ServiceCaseAttachment`.

A fourth call — `GET /api/v1/cases/{id}/attachments` — lists the case's live
attachments. Read SAS URLs are issued lazily by the read endpoint (follow-up
task) with a 5-minute TTL.

## Limits & allow-list

| Setting | Default | Source |
|---------|---------|--------|
| Max attachment size | 20 MB (`20971520` bytes) | `StorageOptions.MaxAttachmentBytes` |
| Write SAS TTL | 30 minutes | `StorageOptions.DefaultWriteSasTtl` |
| Read SAS TTL | 5 minutes | `StorageOptions.DefaultReadSasTtl` |
| Max SAS TTL (clamp) | 1 hour | `StorageOptions.MaxSasTtl` |
| Allowed content types | `image/jpeg`, `image/png`, `image/heic`, `image/webp`, `application/pdf` | `StorageOptions.AllowedAttachmentContentTypes` |

The 20 MB cap is enforced twice: once on the declared size at `/upload-url`
(fast fail before the client even opens a socket), and authoritatively at
`/confirm` via `BlobService.GetPropertiesAsync`. If the real blob is larger or
a disallowed MIME, the confirm endpoint deletes the rogue blob best-effort and
throws — no ledger row is written.

## SAS shape

The API always uses **User Delegation SAS** (not Account SAS). The SAS is
signed with a short-lived delegation key fetched with the API's managed
identity, so revoking the identity revokes every live SAS. Every URL is:

- `sp=` — `r` (read) or `cw` (create+write), never more
- `spr=` — `https` only
- `st=` — now minus 5 minutes (clock skew tolerance)
- `se=` — now plus TTL (30 min write, 5 min read, clamped to 1 h)
- Scoped to a single blob (not container-wide)

## Storage layout

```
attachments/
  {caseId:D}/
    {attachmentId:D}.{ext}
```

`{ext}` is inferred from the client-declared content type (`.jpg` / `.png` /
`.heic` / `.webp` / `.pdf`), optionally preferring the filename extension when
it matches the MIME. The filename the user sees is stored separately as
`OriginalFileName` after server-side sanitisation (path components stripped,
truncated to 256 chars).

## Virus scanning

Defender for Storage (enabled per-subscription) scans every blob on write. If
the scan quarantines a blob the confirm endpoint will see `GetPropertiesAsync`
return `null` (quarantined blobs are hidden from standard reads) and respond
404 — the client must treat the upload as failed and retry. The `NotRead`
metadata tag is not currently surfaced in `ServiceCaseAttachmentDto`.

## CORS

`storage.bicep` (COMP-011 TASK-001) allows the `attachments` container to
accept `PUT`, `GET`, `HEAD` from the staging and prod web origins + the
Expo mobile bundle origin. The mobile app uses a plain `fetch` PUT, so no
preflight is required there.

## Endpoints

### `POST /api/v1/cases/{id}/attachments/upload-url`

Mint a write SAS.

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `fileName` | string | yes | Used only to choose the blob extension. Max 256 chars after sanitisation. |
| `contentType` | string | yes | Must be in the allow-list above (case-insensitive). |
| `sizeBytes` | long | yes | Advisory — real size is re-checked at confirm. Must be `> 0` and `<= MaxAttachmentBytes`. |

**Responses**

| Status | Description |
|--------|-------------|
| 201 Created | Returns `AttachmentUploadUrlDto` — `attachmentId`, `blobContainer` (always `"attachments"`), `blobPath`, `contentType`, `maxSizeBytes`, `uploadUrl`, `expiresAt`. |
| 400 Bad Request | Content type not permitted or declared size too big. |
| 401 Unauthorized | No token, or caller has no access to the case's store and is not DRS staff. |
| 404 Not Found | No case with that id. |

### `POST /api/v1/cases/{id}/attachments/confirm`

Finalise the upload — re-validates the blob and inserts the ledger row.

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `attachmentId` | GUID | yes | Must match the id returned by `/upload-url`. |
| `blobContainer` | string | yes | Must be `"attachments"`. |
| `blobPath` | string | yes | Must start with `"{caseId:D}/"` — guards against confirming a blob that belongs to a different case. |
| `fileName` | string | yes | Original filename for audit. Path components stripped, truncated to 256. |

**Responses**

| Status | Description |
|--------|-------------|
| 201 Created | Returns `ServiceCaseAttachmentDto`. The call is **idempotent** — a second confirm with the same blob path returns the same shape but does not write a new row. |
| 400 Bad Request | Wrong container, bad blob path prefix, post-upload size overflow, or MIME not in allow-list. On size/MIME failure the blob is best-effort deleted. |
| 401 Unauthorized | No token, or caller has no access to the case's store and is not DRS staff. |
| 404 Not Found | No case with that id, or the blob at `blobPath` does not exist (upload never reached storage, or Defender quarantined it). |

### `GET /api/v1/cases/{id}/attachments`

List live attachments for the case, oldest first. Soft-deleted rows are
hidden.

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `ServiceCaseAttachmentDto[]`. Empty array if the case exists but has no attachments, and also if the case is missing (the endpoint does not leak case existence). |
| 401 Unauthorized | Caller has no access to the case's store and is not DRS staff. |

## `ServiceCaseAttachmentDto` shape

```jsonc
{
  "id": "…",                  // GUID
  "serviceCaseId": "…",       // GUID
  "blobContainer": "attachments",
  "blobPath": "{caseId}/{attachmentId}.jpg",
  "originalFileName": "stuck-bottle.jpg",
  "contentType": "image/jpeg",
  "sizeBytes": 250000,
  "uploadedByUserId": "…",
  "uploadedAt": "2026-04-21T12:00:00+00:00",
  "deletedAt": null,
  "deletedByUserId": null
}
```
