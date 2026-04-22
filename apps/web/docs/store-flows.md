# Store flows — Today / Alarms / Pickups / Calendar

This document covers the store-persona portal surfaces that power the Butikschef
and Butiksmedarbejder daily workflows. These pages live under
`apps/web/app/(store)/store/` and are built on top of the hooks, helpers and
primitives in `apps/web/src/{hooks,lib,components}/store/`.

The store portal is the web counterpart to the Butiksmedarbejder mobile app —
the screens here map 1:1 to the approved HTML designs (SCR-003, SCR-011..014,
SCR-020, SCR-030..032) produced by the `create-ui` skill.

## Route map

| Path | Screen | Purpose |
|------|--------|---------|
| `/store` | SCR-003 | Today dashboard: next pickup, upcoming pickups, active alarms, open cases, quick actions |
| `/store/alarms` | SCR-011 | Active alarms list with P1/P2/P3 severity tabs |
| `/store/alarms/[id]` | SCR-012 + SCR-013 | Alarm detail + confirm-reset panel (GAP-003 quota gate) |
| `/store/alarms/new-case` | SCR-014 | Open service case (optionally prefilled from an alarm) |
| `/store/alarms/new-case/success` | — | Post-create confirmation |
| `/store/pickups` | — | Chronological list of upcoming pickups (30-day window) |
| `/store/pickups/[id]` | SCR-020 | Pickup detail with Ombook + Aflys actions |
| `/store/pickups/[id]/reschedule` | SCR-032 | Reschedule flow (reuses slot picker) |
| `/store/pickups/new` | SCR-031 | Book-pickup flow with GAP-002 auto-approve UX |
| `/store/pickups/calendar` | SCR-030 | Month calendar; day click routes to `/new?date=YYYY-MM-DD` |

## Data layer

Two React Query hook modules sit behind these pages.

### `src/hooks/use-visits.ts`

| Hook | Endpoint | Notes |
|------|----------|-------|
| `useVisit(id)` | `GET /api/v1/visits/{id}` | 30s stale-time |
| `useUpcomingVisits(storeId, days)` | `GET /api/v1/visits?storeId=&from=&to=` | Skipped when `storeId` is null |
| `useVisitCalendar({ storeId, year, month })` | same | Uses `keepPreviousData` so month-arrow navigation doesn't flash to empty |
| `useVisitSlots(storeId, date)` | `GET /api/v1/visits/slots?storeId=&date=` | Enabled only when both params are present |
| `useCreateVisit()` | `POST /api/v1/visits` | On success, invalidates upcoming + calendar caches |
| `useRescheduleVisit()` | `PATCH /api/v1/visits/{id}/reschedule` | 409 Conflict surfaced verbatim so the page can toast "tidsrum lige booket" |
| `useCancelVisit()` | `POST /api/v1/visits/{id}/cancel` | On success, invalidates the visit + lists |

### `src/hooks/use-rvm.ts`

| Hook | Endpoint | Notes |
|------|----------|-------|
| `useActiveAlarms(storeId)` | `GET /api/v1/rvm/alarms?storeId=&active=true` | 30s stale-time |
| `useAlarm(id)` | — | Reads from the active-alarms cache via `select` |
| `useOpenCases(storeId)` | `GET /api/v1/rvm/cases?storeId=&state=open` | 30s stale-time |
| `useRvmStatus(storeId)` | `GET /api/v1/rvm/status?storeId=` | Fleet status / inventory |
| `useResets(storeId)` | `GET /api/v1/rvm/resets?storeId=` | Drives the GAP-003 "N af M brugt" quota display |
| `useConfirmReset()` | `POST /api/v1/rvm/resets` | On 429 `rvm_quota_exceeded`, the error message is the error code verbatim; the detail page maps that to a redirect to `new-case?alarmId=...` |
| `useOpenCase()` | `POST /api/v1/rvm/cases` | Success returns the new case id |

## Shared UI primitives

| Component | Notes |
|-----------|-------|
| `components/store/calendar-grid.tsx` | Monday-first month grid with roving tabindex. Arrow keys ±1 / ±7, Home/End for row edges, Enter/Space fires `onDaySelect(iso)`. Emits ISO date strings via pure integer math — DST-proof. |
| `components/store/slot-picker.tsx` | Groups slots by local day. Per-row badge from `describeSlotAvailability`. "kun N tilbage" warning when `capacityRemaining ≤ 3`. Disabled rows stay announced to screen readers. |
| `components/store/alarm-severity-pill.tsx` | P1 red, P2 orange, P3 yellow. `emphasis` prop for the larger detail-page treatment. |
| `components/store/status-pill.tsx` | Unified pill for visit + service-case statuses; unknown keys fall through to a grey neutral. |

### `src/lib/store/slot-rules.ts` — GAP-002 presentation logic

The slot picker renders one of four tags per slot:

| Tag | Meaning | UI |
|-----|---------|----|
| `auto-approve` | Slot is > 48 h ahead, server-eligible, and has capacity | green check + "Auto-godkendes" |
| `approval-req` | Slot is bookable but either < 48 h out or not flagged eligible | amber clock + "Kræver godkendelse" |
| `full` | Capacity is exhausted for this slot | disabled, grey |
| `unavailable` | Slot is closed (holiday, maintenance, etc.) | disabled, grey |

The client is **not** the source of truth for auto-approval — the server runs
the real decision on submit. `describeSlotAvailability()` exists purely to keep
the JSX declarative and the in-picker UX consistent. It also downgrades stale
picker sessions (e.g. the tab was left open across midnight) from green to amber
if the 48 h cutoff has since passed.

### `src/lib/store/date-danish.ts`

All date / time rendering is locked to `da-DK` + `Europe/Copenhagen`. Every
helper accepts `Date | string | null | undefined` and collapses null / invalid
input to `""` so callers don't have to guard the DOM. `toCopenhagenISODate()` is
DST-proof — it reads the day-in-local-tz via `Intl.DateTimeFormat`, not by doing
UTC arithmetic on a `Date`.

## Role gates

All routes under `app/(store)/store/` are wrapped by `RequireAuth` in
`(store)/layout.tsx`. Additional page-level gates:

| Action | Gate | Reference |
|--------|------|-----------|
| Confirm RVM reset (POST `/rvm/resets`) | `storeRoleAtLeast(claims, "Købmand")` | GAP-003; also enforced server-side |
| View Today dashboard | `isStorePersona(claims)` | Any store-persona user |
| Book pickup | any store-persona user | Server determines approval path from slot metadata |
| Reschedule / cancel pickup | any store-persona user | Terminal statuses (completed, cancelled) hide the action bar |

The "Bekræft nulstilling" button on `/store/alarms/[id]` is disabled (with a
short explanatory hint) for users below Købmand. Clicking the confirm action
with `actorRole: claims?.storeRole ?? "Købmand"` gives the audit log the real
role the action ran under even when a Købmand+ confirms on behalf of a team.

## GAP-002 auto-approve UX

Three flags come back from `/api/v1/visits/slots`:

- `available` — is the slot even bookable?
- `eligibleForAutoApprove` — server decision, pre-checked
- `capacityRemaining` — integer count; `0` means full

These feed `describeSlotAvailability(slot, now)`. The picker never invents
eligibility; it only *removes* it when the browser clock has moved past the 48 h
cutoff since the slot payload was fetched. On submit, the server decides for
real — `visit.autoApprovedAt` on the response drives the confirmation toast:

- non-null → "Afhentningen er auto-godkendt og planlagt."
- null → "Afhentningen er registreret — DRS godkender den snarest."

On `PATCH /reschedule`, a 409 Conflict keeps the current slot selected so the
user can pick a neighbouring slot without re-opening the date input.

## GAP-003 reset quota UX

The Butikschef / Købmand confirms an RVM reset from `/store/alarms/[id]`. The
page reads today's resets via `useResets()` and displays "N af M brugt i dag",
with M taken from the most recent reset's `dailyCap` (default 5 if no resets
yet today).

When the user is already over quota and still tries, the API responds 429 with
`errorCode: "rvm_quota_exceeded"`. The hook throws with that exact message,
the page toasts *"Daglig kvote nået — opret i stedet en sag"*, and redirects
to `/store/alarms/new-case?alarmId={id}` so the user keeps momentum.

## Accessibility

- **Calendar**: `role="grid"` with column headers, Monday-first week, roving
  tabindex, arrow-key navigation, Enter / Space to select. Announces the
  Danish short date + pickup count in each cell's `aria-label`.
- **Slot picker**: disabled rows use `aria-disabled` instead of the `disabled`
  attribute so screen readers still announce why the slot is unavailable.
- **Alarm severity tabs**: `role="tablist"` / `aria-selected` on tab buttons.
- **Cancel/reset confirm panels**: inline rather than modal, so keyboard users
  don't have to manage focus-trap state.

## Testing

Unit tests live under `apps/web/tests/store/`:

- `slot-rules.test.ts` — truth table for `describeSlotAvailability`, the 48 h
  cutoff, and DST-boundary cases.
- `date-danish.test.ts` — null / invalid handling, Copenhagen tz correctness,
  DST-boundary rendering, `formatRelativeDay` today/tomorrow/yesterday.
- `calendar-grid.test.tsx` — month math (leap years, 30/31-day months),
  Monday-first layout, roving tabindex, full arrow-key navigation, Enter /
  Space selection, visit-bucketing.

E2E coverage for JRN-003 (Book Pickup) and JRN-004 (Reset RVM → Open Case) is
scheduled as a follow-up task once the backend reaches a deployable-to-staging
state — the flows compose over the real `/api/v1/visits/slots` and
`/api/v1/rvm/resets` endpoints which are still under active development.

## Known follow-ups

- `apps/web/app/api/proxy/notifications/[...path]/route.ts` currently forwards
  to `/api/notifications` but the backend mounts under `/api/v1/notifications`
  — tracked as a small fix-up.
- Playwright E2E coverage of JRN-003 + JRN-004 (deferred until backend is
  staging-deployable).
- Confirm that `/api/v1/visits/slots` is implemented on the backend — the
  frontend hook is wired against that URL and fallbacks through an empty
  array on 404, but the endpoint is expected as part of COMP-005 work.
