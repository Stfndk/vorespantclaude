# Visits API (`/api/v1/visits`)

Implements the pickup-order / wash-area visit domain — journeys **JRN-003** (request a pickup) and **JRN-004** (calendar + reschedule). All endpoints require an authenticated caller. Store-scoped authorisation is enforced inside each handler via `IUserContext.CanAccessStore(storeId)` — DRS workforce (KS/TSG) get a wildcard, store personas are restricted to the stores printed in their token's `storeId` claim.

All write endpoints are transactional-outbox-atomic: the SQL UPDATE/INSERT and the `OutboxMessages` row that drives the Service Bus publish commit in the same database transaction. Concretely, a crash between the two is impossible — consistent with the `IMessagePublisher.EnqueueAsync` contract introduced in COMP-012 TASK-002.

## Aggregate state machine

The `Visit` domain aggregate tracks nine canonical states. State transitions live in `Vorespant.Domain.Visits.Visit` and always raise a `VisitStateChangedEvent` in-process; the application handler drains these events onto the outbox after a successful INSERT/UPDATE.

| State | Meaning | Reachable from |
|-------|---------|----------------|
| `Requested` | Freshly raised, GAP-002 evaluation pending | — (initial) |
| `PendingApproval` | GAP-002 blocked: short lead time or no capacity | `Requested`, `Reschedule` |
| `AutoApproved` | GAP-002 cleared; visit is bookable | `Requested`, `PendingApproval` (via staff), `Reschedule` |
| `Scheduled` | Driver assignment confirmed (upstream system) | `AutoApproved` |
| `Completed` | Pickup completed on the ground | `Scheduled` |
| `Cancelled` | Cancelled before completion | any pre-terminal |

Invalid transitions throw `VisitStateException` with an error code such as `visit_invalid_transition_reschedule`; the global exception middleware maps these to **409 Conflict** with the code surfaced in `type`.

## GAP-002 auto-approve

A visit clears the auto-approve rule when **both** of the following hold:

1. `ScheduledForUtc - now ≥ 48h`
2. The target store has remaining capacity for the calendar day (`IVisitCapacityService.HasCapacityAsync`)

Anything else parks the visit in `PendingApproval` with a human-readable reason stamped into `Notes`. Rescheduling re-runs GAP-002 — a previously-approved visit moved inside the 48h window drops back to `PendingApproval`.

## Endpoints

### `POST /api/v1/visits/`

Request a new visit.

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store. |
| `scheduledForUtc` | ISO 8601 UTC | yes | Offset must be `+00:00`. Lead time ≥ 12h. Must be a Danish business day. |
| `requestedByUserId` | GUID | yes | Who initiated the request (for audit). |
| `notes` | string | no | Max 500 chars. |

**Responses**

| Status | Description |
|--------|-------------|
| 201 Created | Returns `VisitDto`. Status will be `autoapproved` or `pendingapproval`. |
| 400 Bad Request | Validation failed — body is RFC 9457 ProblemDetails with `errors` dictionary. |
| 401 Unauthorized | No/invalid token, or caller has no access to the store. |

### `GET /api/v1/visits/{id}`

Fetch a single visit.

| Status | Description |
|--------|-------------|
| 200 OK | Returns `VisitDto`. |
| 404 Not Found | Visit not found, soft-deleted, or the caller cannot access its store. |

### `GET /api/v1/visits/?storeId={guid}&windowDays={int}`

List upcoming live visits for a store. `windowDays` defaults to `30`.

### `GET /api/v1/visits/calendar?storeId={guid}&year={int}&month={int}`

Return every live visit that falls inside the given Europe/Copenhagen calendar month. Local month boundaries are converted to UTC via `IClock.CopenhagenTz` before the SQL query — DST boundaries are handled correctly.

### `PATCH /api/v1/visits/{id}/reschedule`

Move a visit to a new time. Re-runs GAP-002 — the visit may bounce back to `PendingApproval` even if it was previously `AutoApproved`.

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `newScheduledForUtc` | ISO 8601 UTC | yes | Same rules as `scheduledForUtc` on create. |
| `reason` | string | no | Stamped onto the aggregate's `Notes`. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns the updated `VisitDto`. |
| 400 Bad Request | Validation failed. |
| 409 Conflict | Invalid state transition (`visit_invalid_transition_reschedule`) or stale `RowVersion` (`concurrency_conflict`). |

### `POST /api/v1/visits/{id}/cancel`

Cancel from any pre-terminal state. Body is optional:

```json
{ "reason": "store closed" }
```

Returns 409 with `visit_invalid_transition_cancel` if the visit is already `Cancelled` or `Completed`.

### `POST /api/v1/visits/{id}/approve`

DRS staff only (`DrsKs` or `DrsTsg`). Flips a `PendingApproval` visit to `AutoApproved`. Returns 403 for non-staff callers and 409 (`visit_invalid_transition_staff-approve`) if the visit is not in `PendingApproval`.

## `VisitDto` response shape

```json
{
  "id": "019db32a-…",
  "storeId": "019db328-…",
  "scheduledFor": "2026-04-28T07:00:00+00:00",
  "status": "autoapproved",
  "requestedByUserId": "019db329-…",
  "notes": null,
  "autoApprovedAt": "2026-04-21T08:00:00+00:00"
}
```

`status` is always lowercase (mapped from `VisitDomainStatus`). `autoApprovedAt` is `null` unless the visit has ever cleared the auto-approve rule.

## Error codes

| Code | HTTP | When |
|------|------|------|
| `validation` | 400 | FluentValidation rejected the request body/query. |
| `unauthorized` | 401 | No token, invalid token, or caller has no access to the target store. |
| `not_found` | 404 | Visit does not exist or has been soft-deleted. |
| `visit_invalid_transition_reschedule` | 409 | Reschedule attempted from a terminal state. |
| `visit_invalid_transition_cancel` | 409 | Already cancelled or completed. |
| `visit_invalid_transition_complete` | 409 | Complete attempted on a visit that is not `Scheduled`. |
| `visit_invalid_transition_staff-approve` | 409 | ApproveByStaff called on a visit that is not `PendingApproval`. |
| `concurrency_conflict` | 409 | Stale `RowVersion` — another writer updated the aggregate since it was read. Client should refresh and retry. |

## Configuration

| Key | Default | Description |
|-----|---------|-------------|
| `Visits:Capacity:DefaultDailyCap` | `2` | Daily pickup cap used by `VisitCapacityService` when a store has no specific override. Per-store overrides are deferred to COMP-008. |

All other configuration is inherited from the shared `ISqlConnectionFactory`, `IMessagePublisher`, and `IClock` services — no Visits-specific secrets live in Key Vault.
