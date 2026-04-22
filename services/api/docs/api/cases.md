# Cases API (`/api/v1/cases`)

The service-case surface used by the store app's "Sager" tab and the fallback path from journey **JRN-002** when the RVM reset quota is exhausted. All endpoints require an authenticated caller. Store-scoped authorisation is enforced in-handler; DRS staff bypass the store check on read.

Every write path is **transactional-outbox-atomic** — the SQL `INSERT/UPDATE` and the `OutboxMessages` row that drives the `service-case-events` Service Bus publish commit in the same database transaction.

## Aggregate state machine

`ServiceCase` lives in `Vorespant.Domain.Rvm.ServiceCase`. Transitions raise `ServiceCaseStateChangedEvent` in-process; the handler drains the buffer onto the outbox after persisting.

| State | Meaning | Reachable from |
|-------|---------|----------------|
| `Open` | Newly opened; awaiting triage | — (initial) |
| `InProgress` | Picked up by field tech | `Open` |
| `Escalated` | Handed to DRS TSG | `Open`, `InProgress` |
| `Resolved` | Fix applied; awaiting customer confirmation | `InProgress`, `Escalated` |
| `Closed` | Final — confirmed by the købmand or auto-closed after 72h | `Resolved` |
| `Cancelled` | Closed without a fix (duplicate, false alarm, etc.) | any pre-terminal |

Invalid transitions throw `ServiceCaseStateException` with a code such as `servicecase_invalid_transition_escalate`; the global exception middleware maps these to **409 Conflict** with the code surfaced in `type`.

## Tomra ticket mirroring

Creating a case attempts to mint a Tomra ticket via `IDisAdapter.CreateTicketAsync`. The DIS call is **outside** the DB transaction — the local case is the source of truth, the ticket id is nice-to-have. If DIS fails, the case is still created, a warning is logged, and the `Tomra Mirror` worker (COMP-006) retries the mirror later. See `docs/api/rvm.md` for the stubbed DIS behaviour prior to COMP-007.

## Endpoints

### `POST /api/v1/cases/`

Open a service case.

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store. |
| `rvmSerial` | string | yes | 1..64 chars. Must belong to the store. |
| `description` | string | yes | 1..2000 chars. What the user saw. |
| `openedByUserId` | GUID | yes | Author. Normally `IUserContext.UserId`. |
| `actorRole` | string | no | `kobmand`, `medarbejder`, `drs`, etc. — audit only. |

**Responses**

| Status | Description |
|--------|-------------|
| 201 Created | Returns `ServiceCaseDto` with `status=open` and the synthesised `tomraTicketId` when DIS succeeded. |
| 400 Bad Request | Validation error. |
| 401 Unauthorized | Missing token, or caller has no access to the store. |

### `GET /api/v1/cases/{id}`

Fetch a single service case.

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `ServiceCaseDto`. |
| 401 Unauthorized | Caller has no access to the case's store and is not DRS staff. |
| 404 Not Found | No case with that id. |

### `GET /api/v1/cases/`

List cases for a store, filtered by tab.

**Query parameters**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store. |
| `tab` | string | no | `open` (default: Open\|InProgress\|Escalated), `resolved`, `closed` (Closed\|Cancelled), or `all`. Unknown values fall back to `open`. |
| `take` | int | no | 1..200; defaults to 50. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `ServiceCaseDto[]` ordered by `OpenedAt` descending. |

### `POST /api/v1/cases/{id}/escalate`

Hand the case off to DRS TSG. **Købmand+ only.**

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `actorUserId` | GUID | yes | The caller. |
| `actorRole` | string | yes | Audit value. |
| `reason` | string | no | Free-text reason; surfaced in the case detail view. Max 1000 chars. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns updated `ServiceCaseDto` with `status=escalated`. |
| 400 Bad Request | Validation error. |
| 401 Unauthorized | No/invalid token or no store access. |
| 403 Forbidden | Caller does not meet the `RequireKobmandOrAbove` policy. |
| 404 Not Found | No case with that id. |
| 409 Conflict | Illegal transition (e.g. already Closed) — code in `type`. |

## Wire-format vocabulary

The DTO renders lowercase status strings for UI stability: `"open"`, `"in-progress"`, `"escalated"`, `"resolved"`, `"closed"`, `"cancelled"`. `InProgress` ↔ `"in-progress"` is the only non-identity mapping.
