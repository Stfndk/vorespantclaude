# Profile API (`/api/v1/profile`)

The Profile module is the boot-time "who am I" surface the mobile and web clients
call on every cold start (journey **JRN-006**). It also carries the editable-field
patch the Settings screen uses. The CVR-lookup + staff-invite surfaces that round
out JRN-006 are **deferred to COMP-007 TASK-002** — the Graph API workforce
adapter is needed before those endpoints can do anything useful, so they are
advertised as `501 Not Implemented` stubs in the meantime.

All endpoints require an authenticated caller. The identity is taken from the
ambient `IUserContext` — handlers never accept a user id in the body.

## Consolidated read — `GET /api/v1/profile/me`

Returns the consolidated view the clients need to render the header, chain
picker, and settings screen on login. The response is deliberately flat: one
HTTP call, no N+1.

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns `UserProfileDto`. |
| 401 Unauthorized | No/invalid token. |

**First-login behaviour.** If the caller's `vp.[User]` row is missing (first
contact from Entra External ID), the handler seeds the row from the token
claims (`displayName`, `persona`, default locale `da-DK`) before re-reading.
The round-trip is invisible to the client — no explicit onboarding call is
required for store personas.

**Store scoping.** `stores` reflects the caller's accessible set:

- **DRS workforce (`DrsKs`/`DrsTsg`)** — receives every row in `vp.UserStore`
  without filtering (wildcard). Intended for back-office tooling that spans
  chains.
- **Store personas (`Flaskedreng`/`Souschef`/`Kobmand`/`Distriktchef`/`Hovedkontor`)**
  — receives only the intersection of their assignments and the `storeId`
  claims in their token. An empty intersection returns an empty array, never
  a 401; the app renders the "no stores assigned" state.

**Notification preferences.** Every category in the GAP-007 catalogue (see
[error-codes.md](../error-codes.md) for the full list) is always represented in
the response. If a user has never saved preferences for a category, the
handler pads it with the default shape: enabled, in-app only, minimum severity
`info`, no quiet hours. This keeps the settings screen render-path null-free.

## Editable-field patch — `PATCH /api/v1/profile/me`

Updates the three fields the user owns. All fields are optional — sending an
empty body is a legal no-op keepalive.

**Request body**

| Field | Type | Optional | Notes |
|-------|------|----------|-------|
| `displayName` | string | yes | 1–100 characters. |
| `preferredLocale` | string | yes | One of `da-DK`, `en-GB`, `en-US`. Extending the list requires a coordinated change with the web + mobile i18n bundles. |
| `defaultStoreId` | string | yes | Must be in the caller's accessible set. |

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns the freshly refreshed `UserProfileDto` so the client avoids a follow-up GET. |
| 400 Bad Request | Validation failed — body is RFC 9457 ProblemDetails with `errors` dictionary. |
| 401 Unauthorized | No/invalid token, or caller has no access to the supplied `defaultStoreId`. |
| 404 Not Found | Caller's user row is gone (Entra deprovisioning race). |

The update runs inside a single SQL transaction. Non-null fields land via
`COALESCE(@X, X)` so a partial patch never clears a value the caller didn't
touch.

## Stub endpoints (501 until COMP-007 TASK-002)

These are advertised in OpenAPI so the mobile and web clients can compile
against the contract today. Each returns a `501 Not Implemented` ProblemDetails
with `type: https://vorespant.dk/errors/not_implemented`.

| Path | Purpose | Blocked by |
|------|---------|-----------|
| `POST /profile/onboarding` | CVR-lookup-driven store onboarding flow. | DIS CVR integration. |
| `POST /profile/staff/invite` | Invite a Flaskedreng / Souschef to the store via workforce invite. | Graph API workforce adapter. |

## `UserProfileDto` response shape

```json
{
  "userId": "019db501-0000-0000-0000-000000000001",
  "displayName": "Nanna Nielsen",
  "email": "nanna@koebmand.dk",
  "preferredLocale": "da-DK",
  "role": "Kobmand",
  "persona": "kobmand",
  "isDrsStaff": false,
  "stores": [
    {
      "storeId": "S-100",
      "name": "Netto Amager",
      "chainId": "netto",
      "isDefault": true
    }
  ],
  "chainId": null,
  "notificationPreferences": [
    {
      "category": "alarmer",
      "enabled": true,
      "channels": ["inapp", "push"],
      "minimumSeverity": "warning",
      "quietHoursStart": null,
      "quietHoursEnd": null
    }
  ]
}
```

`role` is the `VoresPantRole` enum serialised as a string. `persona` is the raw
lowercase claim — handy for diagnostics and for the admin tooling that mirrors
what the token carried.

## Error codes

| Code | HTTP | When |
|------|------|------|
| `validation` | 400 | FluentValidation rejected the body. |
| `unauthorized` | 401 | No/invalid token, or `defaultStoreId` outside caller's access set. |
| `not_found` | 404 | User row missing — caller was deprovisioned in Entra but still holds a token. |
| `not_implemented` | 501 | Onboarding / staff-invite stubs — returned until COMP-007 TASK-002 lands. |

## Configuration

No Profile-specific configuration keys. The module uses the shared
`ISqlConnectionFactory`, `IUnitOfWork` (borrowed from the Visits module, since
both write paths share a single SQL transaction shape), and `IUserContext`
services.
