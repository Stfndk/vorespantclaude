# RVM API (`/api/v1/rvm`)

Implements the RVM alarm + remote-reset surface — journey **JRN-002** "See alarm → try reset → fall back to service case when quota exhausted". All endpoints require an authenticated caller. Store-scoped authorisation is enforced inside each handler via `IUserContext.CanAccessStore(storeId)`; DRS workforce (KS/TSG) get a wildcard, store personas are restricted to the stores printed in their token's `storeId` claim.

The reset endpoint additionally requires the `RequireKobmandOrAbove` policy — plain `medarbejder` accounts cannot trigger resets on their own. This is a business rule baked into the requirements, not a security defence-in-depth measure.

## GAP-003 — daily reset quota

Each RVM is allowed **3 remote resets per Europe/Copenhagen day**. The counter lives in `rvm.ResetQuota` keyed by `(RvmSerial, DayLocal)`. The reserve is a single atomic `MERGE ... WITH (HOLDLOCK) ... WHERE Counter < @DailyCap` in `DapperRvmResetRepository.TryReserveQuotaAsync`; concurrent callers cannot both squeeze past the cap because the reserve happens inside the same database transaction that persists the `RvmReset` row.

When the cap is reached, the handler raises `RvmQuotaExceededException` and the global exception middleware turns that into **429 Too Many Requests** with the stable error code `rvm_quota_exceeded` and the following extension fields:

```json
{
  "type": "https://vorespant.dk/errors/rvm_quota_exceeded",
  "title": "RVM VP-0001 has already used its daily reset quota (3/3). Open a service case instead.",
  "status": 429,
  "correlationId": "...",
  "rvmSerial": "VP-0001",
  "usedResets": 3,
  "dailyCap": 3
}
```

The mobile client surfaces the `title` verbatim on the reset screen and presents the "Open service case" affordance when it sees this code.

## DIS integration

Remote resets are sent to Tomra DIS via `IDisAdapter.SendRvmResetAsync`. The DIS call happens **inside** the database transaction scope — if DIS rejects the reset, the quota reserve rolls back and the failed attempt does not count against the daily cap. Until COMP-007 ships the HTTP-backed adapter, `StubDisAdapter` returns synthetic success and logs a `[STUB]` warning.

## Endpoints

### `GET /api/v1/rvm/alarms`

List the currently active alarms for a store. Ordered by severity (`P1` first), then `OccurredAt` descending.

**Query parameters**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store. |
| `take` | int | no | 1..200; defaults to 50. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `RvmAlarmDto[]`. |
| 401 Unauthorized | Missing token, or caller has no access to the store. |

### `GET /api/v1/rvm/{serial}/status`

Combined RVM status: active alarms, quota remaining today, and live service-case count. This is the dashboard tile payload.

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `RvmStatusDto { rvmSerial, storeId, activeAlarms, usedResetsToday, dailyCap, remainingResets, liveCaseCount }`. |

### `POST /api/v1/rvm/{serial}/reset`

Trigger a remote reset. **Købmand+ only.**

**Request body**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store; the RVM must belong to it. |
| `triggeringAlarmId` | GUID | no | Optional — the alarm that prompted the reset (for audit). |
| `actorUserId` | GUID | yes | The caller. Normally sourced from `IUserContext.UserId`. |
| `actorRole` | string | yes | Caller role for audit (`kobmand`, `hovedkontor`, `drs`, etc.). |

**Responses**

| Status | Description |
|--------|-------------|
| 201 Created | Returns `RvmResetDto` with `outcome=success` and `usedResetsToday` / `dailyCap`. |
| 400 Bad Request | Validation error. |
| 401 Unauthorized | No/invalid token, or caller has no access to the store. |
| 403 Forbidden | Caller does not meet the `RequireKobmandOrAbove` policy. |
| 429 Too Many Requests | GAP-003 cap reached — see `rvm_quota_exceeded` above. |

### `GET /api/v1/rvm/resets`

Recent reset history for a store. Useful for the audit trail tab on the admin UI.

**Query parameters**

| Field | Type | Required | Notes |
|-------|------|----------|-------|
| `storeId` | GUID | yes | Caller must have access to this store. |
| `windowDays` | int | no | 1..90; defaults to 7. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `RvmResetDto[]` ordered by `RequestedAt` desc. |

## Outbox events

A successful reset (outcome `Success` or `Failed`) enqueues an `RvmResetCompletedEvent` onto the `rvm-events` Service Bus topic via the transactional outbox. Subscribers include the notifications worker (toast on store app) and the KPI reducer.
