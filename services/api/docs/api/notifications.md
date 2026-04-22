# Notifications API (`/api/v1/notifications`)

In-app notification feed + unread-badge + per-category preferences (GAP-007).
All endpoints require an authenticated caller. The inbox rows key on
`UserId` so there is no cross-store authZ concern — the shape is inherently
per-caller.

## Data model

`vp.NotificationInbox` stores one row per delivered notification:

| Column | Type | Notes |
|--------|------|-------|
| `Id` | GUID PK | Used as the `POST /{id}/read` path parameter. |
| `UserId` | NVARCHAR | The target user. |
| `Category` | NVARCHAR(32) | One of the GAP-007 categories (see below). |
| `Severity` | NVARCHAR(16) | `info` / `warning` / `critical`. |
| `Title` / `Body` | NVARCHAR | Pre-localised by the producer (worker respects the user's `preferredLocale`). |
| `DeepLink` | NVARCHAR NULL | Client-side route to open on tap. |
| `StoreId` | NVARCHAR NULL | Null for account-wide items (e.g. system broadcasts). |
| `CreatedUtc` | DATETIMEOFFSET | Newest-first ordering key. |
| `ReadUtc` | DATETIMEOFFSET NULL | Filtered index on `(UserId) WHERE ReadUtc IS NULL` powers the badge + unread feed. |

## Inbox feed — `GET /api/v1/notifications`

Paginated, newest-first feed for the caller. Uses seek-method pagination via an
opaque cursor — new rows arriving between pages do not cause duplicates or
skips.

**Query parameters**

| Key | Type | Default | Notes |
|-----|------|---------|-------|
| `cursor` | string | — | Opaque token returned by the previous page. |
| `pageSize` | int | 25 | Clamped to 1..100. |
| `onlyUnread` | bool | `false` | When `true`, the badge-drawer fast-path: only unread items. |

**Response (200 OK)**

```json
{
  "items": [
    {
      "id": "c7d0a…",
      "category": "alarmer",
      "severity": "warning",
      "title": "RVM 12 er i fejl",
      "body": "Sensor 3 rapporterer ingen respons.",
      "deepLink": "/rvms/RVM-12",
      "storeId": "S-100",
      "createdUtc": "2026-04-21T08:00:00+00:00",
      "readUtc": null
    }
  ],
  "unreadCount": 14,
  "nextCursor": "MjAyNi0w…"
}
```

`unreadCount` is a global count for the caller — not limited to the current
page — so clients can update the header badge from the same call.

`nextCursor` is `null` when the caller has reached the end of the feed.

## Badge probe — `GET /api/v1/notifications/unread-count`

Single integer in the body. Hit every 60s by the mobile/web shells for the
header badge — kept separate from the inbox listing so the polling path stays
cheap.

## Mark as read — `POST /api/v1/notifications/{id}/read`

Mark a single row as read. Idempotent: a second call for the same row is a
no-op and still returns 204.

| Status | Description |
|--------|-------------|
| 204 No Content | Row was read or was already read. |
| 401 Unauthorized | No/invalid token. |
| 404 Not Found | Row does not exist or belongs to another caller. |

## Mark all as read — `POST /api/v1/notifications/read-all`

Flushes every unread item for the caller in one SQL statement. Body is an
integer: the number of rows that transitioned.

## Preferences

### `GET /api/v1/notifications/preferences`

Returns the padded preference set for the caller. Delegates to the profile
query so the boot-time `/profile/me` and the settings screen stay in sync.

### `PUT /api/v1/notifications/preferences`

Replaces preferences for the supplied categories. Categories that are not in
the payload are preserved as-is — the client can send a single-entry patch
when the user flips one toggle.

**Request body**

```json
{
  "preferences": [
    {
      "category": "alarmer",
      "enabled": true,
      "channels": ["inapp", "push"],
      "minimumSeverity": "warning",
      "quietHoursStart": "22:00",
      "quietHoursEnd": "07:00"
    }
  ]
}
```

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Returns the full padded preference set (every GAP-007 category). |
| 400 Bad Request | Validation failed — RFC 9457 ProblemDetails with `errors`. |
| 401 Unauthorized | No/invalid token. |

## GAP-007 category catalogue

The six canonical categories — every row in the inbox and every entry in the
preferences array uses one of these literals:

| Category | Purpose |
|----------|---------|
| `alarmer` | RVM alarms, hardware faults. |
| `godkendelser` | Pending approvals the caller can action (visits, ±10% deposit deviations). |
| `afhentninger` | Pickup scheduling, driver-on-way, delivery complete. |
| `service` | Service-case lifecycle: ticket raised, technician on-site, resolved. |
| `personale` | Staff invites, role changes, access events. |
| `rapporter` | KPI report rendering complete, subscription snapshots. |

## Channel + severity enums

| Channels | Severities |
|----------|-----------|
| `inapp` (always delivered) | `info` |
| `email` | `warning` |
| `sms` | `critical` |
| `push` | |

The settings UI maps these literals to DRS-branded toggle rows.

## Error codes

| Code | HTTP | When |
|------|------|------|
| `validation` | 400 | FluentValidation rejected the preferences payload. |
| `unauthorized` | 401 | No/invalid token. |
| `not_found` | 404 | `POST /{id}/read` for a row that is not in the caller's inbox. |

## Configuration

No Notifications-specific Key Vault secrets. Uses the shared
`ISqlConnectionFactory` + `IUnitOfWork` (same SQL database as Profile/Visits).
