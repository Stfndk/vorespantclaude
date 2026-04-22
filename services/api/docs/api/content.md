# Content API

CMS-authored reference material that the mobile and web clients render inside
the learn / help sections. All responses are scoped to the caller's role
token — a Flaskedreng sees floor-staff material; a Købmand sees the manager
guides; DRS staff see the unfiltered catalogue via the `all` audience token.

All endpoints are under `/api/v1/content` and require authentication.

## Audience & scoping

Every authored row (`vp.Article`, `vp.Faq`, `vp.Video`) carries an
`Audience` column — a comma-separated list of role tokens, or the literal
`all`. Matching is case-insensitive against the caller's lowercase role
token (`flaskedreng`, `souschef`, `kobmand`, `distriktchef`, `hovedkontor`,
`drsks`, `drstsg`). A row with `Audience = "all"` is visible to everyone.

## GET /articles (alias: `/guides`)

Returns published articles newest-first. `Body` is Markdown the clients
render with their own typography. `/guides` is a legacy alias kept alive
while the mobile app rolls forward — new clients should use `/articles`.

### Caching

The handler caches the result for **30 minutes** per role token. CMS edits
propagate within one cache lifetime, which is the agreed publishing SLA.

### Response — `200 OK`

```json
[
  {
    "id": "019e...",
    "slug": "sortere-flasker-korrekt",
    "title": "Sådan sorterer du flaskerne korrekt",
    "body": "# Overskrift\n\nMarkdown body…",
    "category": "håndtering",
    "audience": "flaskedreng,souschef",
    "publishedUtc": "2026-04-20T08:00:00+00:00"
  }
]
```

## GET /faqs

Frequently-asked-questions. Ordered by editor-defined `sortOrder`, then
alphabetically by question. Same role-scoped 30-minute cache as
`/articles`.

### Response — `200 OK`

```json
[
  {
    "id": "019e...",
    "question": "Hvad gør jeg ved en rød lampe?",
    "answer": "Tryk F1 på displayet …",
    "category": "alarmer",
    "sortOrder": 10
  }
]
```

## GET /videos

Training videos the caller is entitled to see. The per-user `watched` flag
is joined in server-side from `vp.VideoWatch` so the UI can render a "seen /
unseen" indicator without a second call.

### Response — `200 OK`

```json
[
  {
    "id": "019e...",
    "slug": "onboarding-flaskedreng",
    "title": "Introduktion for nye Flaskedrenge",
    "summary": "5-minutters rundvisning af sorteringspladsen.",
    "category": "onboarding",
    "audience": "flaskedreng",
    "duration": "00:05:12",
    "streamUrl": "",
    "watched": false,
    "publishedUtc": "2026-04-18T10:00:00+00:00"
  }
]
```

`streamUrl` is intentionally empty until COMP-011 TASK-002 wires up the SAS
issuer against the blob container. Clients treat an empty `streamUrl` as a
"refresh the list before playing" signal.

`duration` is an ISO-8601 `TimeSpan` (`hh:mm:ss`) — the same shape .NET
serialises by default.

Unlike `/articles` and `/faqs`, the video list is **not** cached — the
per-user watched flag and the soon-to-come short-lived SAS URL both require
a fresh read.

## POST /videos/{id}/watch

Marks the video as started-by-caller. Idempotent — a second call for the
same `(userId, videoId)` pair is a no-op.

### Responses

| Status             | Description                                            |
| ------------------ | ------------------------------------------------------ |
| 204 No Content     | Watch row recorded (or already existed).               |
| 401                | Caller not authenticated.                              |
| 404                | Video does not exist.                                  |

## GET /announcements

Returns `501 Not Implemented` with `type: https://vorespant.dk/errors/not_implemented`.
Announcements are broadcasts fanned out via the notifications inbox —
finished in COMP-006 TASK-003 when the notifications worker ships. The
route is reserved now so the mobile client can wire the call site without
blocking on the worker.

## Error codes

| Code             | HTTP | When                                                      |
| ---------------- | ---- | --------------------------------------------------------- |
| `unauthorized`   | 401  | Caller is not authenticated.                              |
| `not_found`      | 404  | `videoId` passed to `/videos/{id}/watch` does not exist.   |
| `not_implemented`| 501  | `/announcements` (see above).                             |

## Configuration

The module reads no configuration of its own beyond the shared SQL and cache
modules. The blob container holding video media is provisioned via
COMP-011 — once that adapter exists, an additional `Content:BlobContainer`
setting will be added to `appsettings` and `docs/configuration.md`.
