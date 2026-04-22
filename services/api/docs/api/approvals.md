# Approvals API

The approvals module implements GAP-001 — the ±10 % deposit-deviation approval
flow — plus a generic købmand-or-above approval queue that other domains
(visits, pickups) can reuse. Aggregate state machine: `Pending → Approved |
Rejected | Withdrawn` (see
[`ApprovalRequest`](../../src/Vorespant.Domain/Approvals/ApprovalRequest.cs)).

All endpoints are under `/api/v1/approvals` and require authentication.
Decisions (approve / reject) additionally require the
`RequireKobmandOrAbove` policy; withdrawal is scoped to the original raiser
inside the handler and therefore only needs basic auth.

## GET /pending

Returns the caller's in-scope pending approvals plus a summary snapshot
(`pendingCount`, `oldestPendingUtc`) that lets the UI render the inbox badge
without a second call.

### Query parameters

| Name  | Type | Default | Range  | Description                                                                 |
| ----- | ---- | ------- | ------ | --------------------------------------------------------------------------- |
| limit | int  | 50      | 1..200 | Row cap. `0` or negative → default; anything above 200 is clamped silently. |

### Scoping

| Caller                              | What they see                                        |
| ----------------------------------- | ---------------------------------------------------- |
| DRS staff (`drs-ks`, `drs-tsg`, …)  | Every pending approval across every store (wildcard) |
| Store personas (`kobmand`, …)       | Only approvals whose `storeId` is in their token     |

A store user with zero assigned stores always receives an empty page — the
empty-scope fast-path short-circuits the SQL query entirely.

### Response — `200 OK`

```json
{
  "items": [
    {
      "id": "019e...",
      "storeId": "1001",
      "subject": "deposit-deviation",
      "reason": "over_ten_percent",
      "detail": "observed=+14% (expected 72, counted 82)",
      "status": "pending",
      "raisedByUserId": "fe23-...",
      "decidedByUserId": null,
      "decisionNote": null,
      "createdUtc": "2026-04-21T09:12:33+00:00",
      "decidedUtc": null
    }
  ],
  "summary": {
    "pendingCount": 1,
    "oldestPendingUtc": "2026-04-21T09:12:33+00:00"
  }
}
```

`status` is always lowercase. Rows are ordered oldest first (`CreatedUtc ASC,
Id ASC`) so a købmand working the queue sees the FIFO oldest item first.

## POST /{id}/approve

Approve a pending request. Gated on `RequireKobmandOrAbove`.

### Request body (optional)

```json
{ "note": "Counted twice, number matches delivery slip." }
```

`note` is optional, `≤ 500` characters.

### Responses

| Status  | Description                                                                                      |
| ------- | ------------------------------------------------------------------------------------------------ |
| 200 OK  | Approval transitioned to `approved`. Body is the updated `ApprovalDto`.                          |
| 400     | Validation error — typically note over 500 chars (`type: /errors/validation`).                   |
| 401     | Caller is not authenticated or lacks the købmand-or-above role (`type: /errors/unauthorized`).   |
| 404     | The approval does not exist.                                                                     |
| 409     | Aggregate is already decided (`approval_invalid_transition_approved`) or the row was updated by another session (`concurrency_conflict`). |

## POST /{id}/reject

Same contract as `/approve`, but transitions to `rejected`. Note is optional
but strongly encouraged — the decision note renders into the raiser's
notification so they know why.

## POST /{id}/withdraw

Withdraw a pending request the **caller themselves raised**. Not gated on
role, but enforced inside the handler: if `aggregate.RaisedByUserId ≠
_user.UserId`, the caller receives `401`.

### Responses

| Status  | Description                                                                     |
| ------- | ------------------------------------------------------------------------------- |
| 200 OK  | Approval transitioned to `withdrawn`.                                            |
| 401     | Caller is not the raiser.                                                        |
| 404     | The approval does not exist.                                                     |
| 409     | Aggregate is already decided or concurrently updated.                            |

## ApprovalDto — field reference

| Field             | Type                   | Notes                                                                                      |
| ----------------- | ---------------------- | ------------------------------------------------------------------------------------------ |
| `id`              | `Guid`                 | Stable across decisions — the same aggregate id is used in the outbox event.               |
| `storeId`         | `string`               | Free-form DIS store identifier.                                                             |
| `subject`         | `string`               | Domain tag. Today: `deposit-deviation`; future subjects (`visit`, `pickup`) will reuse this. |
| `reason`          | `string`               | Machine-readable reason token the clients localise (e.g. `over_ten_percent`).              |
| `detail`          | `string?`              | Free-form detail the raiser attached.                                                      |
| `status`          | `"pending"|"approved"|"rejected"|"withdrawn"` | Lowercase enum name.                                           |
| `raisedByUserId`  | `string`               | Raiser's user id.                                                                          |
| `decidedByUserId` | `string?`              | Decider — populated on approve / reject / withdraw.                                         |
| `decisionNote`    | `string?`              | Optional note, ≤ 500 chars.                                                                 |
| `createdUtc`      | `DateTimeOffset`       | When raised.                                                                               |
| `decidedUtc`      | `DateTimeOffset?`      | When the decision was recorded.                                                            |

## Outbox contract

Every successful decision (`approve`, `reject`, `withdraw`) appends an
`ApprovalDecidedEvent` to the `approval-events` topic **inside the same SQL
transaction** as the `vp.Approval` update. The notifications worker
(COMP-006) subscribes and fans the event out to the raiser's inbox; the
originating domain (visits, pickups) subscribes by `(subject, decision)` to
proceed or roll back.

```json
{
  "approvalId": "019e...",
  "storeId": "1001",
  "subject": "deposit-deviation",
  "decision": "approved",
  "decidedByUserId": "fe23-...",
  "decidedUtc": "2026-04-21T09:18:02+00:00"
}
```

## Error codes

| Code                                   | HTTP | When                                                                  |
| -------------------------------------- | ---- | --------------------------------------------------------------------- |
| `validation`                           | 400  | FluentValidation failure (e.g. note > 500 chars).                     |
| `unauthorized`                         | 401  | Not authenticated, or lacking the købmand-or-above role on a decision. |
| `not_found`                            | 404  | Approval does not exist.                                              |
| `approval_invalid_transition_approved` | 409  | Aggregate is already decided — caller tried to approve twice.         |
| `approval_invalid_transition_rejected` | 409  | Same, but on reject.                                                  |
| `approval_invalid_transition_withdrawn`| 409  | Same, on withdraw.                                                    |
| `concurrency_conflict`                 | 409  | Stale `RowVersion` — someone else decided first. Re-read and retry.   |

## Configuration

The module reads no configuration of its own beyond what the shared SQL and
Service Bus modules already expose (connection strings, managed identity). No
Approvals-specific environment variables.
