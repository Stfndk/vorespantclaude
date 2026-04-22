# Store-user flows — Today, Alarms, Pickups

This doc covers the three primary tabs that a store user lives in:
**Today** (SCR-003), **Alarms** (SCR-011/012/013/014), and
**Pickups** (SCR-020/021/022). It's the ground truth for how data flows
between screens, which hooks own which cache keys, and the non-obvious
design decisions a future reader will have questions about.

Tab shell: `app/(tabs)/_layout.tsx` renders a 5-tab bar —
`index` (Today), `pickups`, `alarms`, `kpi`, `more`. Legacy deep-links
under the original `visits`, `rvm`, and `profile` routes survive as
redirect shims in `app/(tabs)/` (we can't `rm` files in the sandbox, so
they're hidden from the tab bar via `href: null` and they `<Redirect>`
to the new target when opened).

## Today (SCR-003) — `app/(tabs)/index.tsx`

Source: `useToday()` in `lib/features/today/useToday.ts` — a single
composite `GET /api/v1/today` request. The payload bundles everything
the screen needs:

- `greeting` — first name + store context for the header
- `nextPickup` — the current pickup summary (or `null`)
- `rvms` — per-RVM status cards (ok / warn / error / offline)
- `activeCases` — open P1/P2/P3 cases relevant to this store
- `unreadNotifications` — count used by the bell badge

One request means one spinner on retail Wi-Fi; further screens use more
specific hooks so their cache keys are independent.

## Alarms (SCR-011) — `app/(tabs)/alarms.tsx`

- Hook: `useAlarms(filter)` — one query per `AlarmFilter`
  (`open | resolved-today | mine | all`). Each filter has its own cache
  slice keyed by the filter, so switching tabs is instant after the
  first fetch.
- Server returns an `AlarmListPayload` already grouped by day/label.
  We flatten the groups in `buildRows()` for the FlatList.
- Per-row: severity badge (P1/P2/P3), `relativeAge(openedAt)` local
  helper that emits Danish "4 min siden" / "3 t 15 min siden", and an
  SLA chip driven by `slaState()` + `formatRemaining()` from
  `lib/features/sla.ts`.
- FAB routes to `/alarms/new` (SCR-014 new-case flow).

## Alarm detail (SCR-012) — `app/alarms/[id].tsx`

- Hook: `useAlarm(id)` → `AlarmDetail`.
- Hero uses `severityGradient(sev)` returning a `[string, string]` tuple
  so TypeScript and `expo-linear-gradient` agree on the shape.
- `SlaBar` runs a pulsing opacity animation (`Animated.loop` with
  `Easing.inOut(Easing.ease)`) that stops when the state is `"ok"` —
  the effect returns a cleanup that calls `loop.stop()` on unmount.
- **GAP-003 quota.** When `!canRemoteReset`, the primary "Nulstil RVM"
  button is disabled *and* an orange info card above the action bar
  surfaces `resetQuota.used / max`. The server remains the ultimate
  gate: a 429 response still surfaces as an Alert from the reset sheet.
- Timeline renders a rail + dots; open/escalated events are red, others
  grey.

## Reset sheet (SCR-013) — `app/alarms/[id]/reset.tsx`

Bottom-sheet modal (styled via `justifyContent: "flex-end"` + dim
background on the SafeAreaView root). Requires:

1. a `ResetReason` from a fixed set (`paper-jam`, `panel-unresponsive`,
   `compressor-retry`, `other`),
2. an optional free-text note (max 140 chars), and
3. `canRemoteReset === true` — if blocked, the submit button stays
   disabled and the quota banner turns red.

Submit calls `useRemoteReset(id).mutateAsync({ reason, note })`. Success
→ `Alert` → `router.back()`. Failure → `Alert` with the error message.

## New case (SCR-014) — `app/alarms/new.tsx`

Three severity tiles (Lav / Mellem / Høj mapped to
`drsYellow / drsOrange / error`), two dropdown-style pickers (RVM and
category), a free-text description (≥ 10 chars to enable submit), and a
photo row using `local-${n}` placeholder IDs until the proper upload
wiring lands in TASK-005. An info box explains the Zylinc auto-routing
based on severity + category.

## Pickups list (`app/(tabs)/pickups.tsx`)

Pull-to-refresh FlatList sourced from `useToday().nextPickup`
(today's pickup only — the full list endpoint is v2). Handles
`driver === null` with "Chauffør tildeles senere". Tapping a row routes
to `/pickups/${id}`.

## Pickup detail (SCR-020) — `app/pickups/[id].tsx`

- Hook: `usePickup(id)` → `PickupDetail`.
- Green `LinearGradient` hero (`drsGreen` → `drsGreenDark`).
- CS-box list card shows the first 4 boxes and an overflow row
  `"+N bokse mere — M enheder"` for the rest.
- Footer: **Flyt afhentning** (secondary) and **Tæl CS-bokse** (primary
  → `/pickups/${id}/count`).

## Count screen (SCR-021) — `app/pickups/[id]/count.tsx`

- Hooks: `usePickup`, `usePickupCounts`, `useSaveCounts`.
- State: `counts: Record<boxId, BoxCount>` hydrated from the server in
  `useEffect` when `usePickupCounts` resolves.
- Core mutator: `updateCount(next, note?)` clamps via `clampCount`,
  merges into state, and **also** builds a fresh `newCounts` array from
  `counts + next` (not from stale state after `setCounts`) before
  calling `save.mutate({ pickupId, counts: newCounts })` — fire-and-
  forget so rapid ±1 taps don't queue. Under `exactOptionalPropertyTypes`
  we spread the optional `note` conditionally so we never assign
  `undefined` to a `readonly note?: string`.
- Variance UI comes from `counter.ts`: `computeVariance`,
  `isWithinAutoApprove`, `formatDelta`, `formatInt` — all unit-tested in
  `tests/unit/counter.test.ts`.
- Progress bar: `${((idx + 1) / boxes.length) * 100}%`.
- Last-box footer flips from "Næste boks →" to "Gå til godkendelse" and
  routes to `/pickups/${id}/signoff`.

## Sign-off (SCR-022) — `app/pickups/[id]/signoff.tsx`

- Totals card: counted vs. expected, variance pill coloured by
  `isWithinAutoApprove` — green for ±10 % (auto-approved), orange
  otherwise (ops review).
- Per-RVM breakdown grouped by `box.rvmId` using a `Map` + sort.
- **Signature pad trade-off.** We don't ship Skia in the mobile bundle;
  instead the pad is a `PanResponder` attached to an `<Svg>` containing
  one `<Path>` per stroke. Each stroke accumulates as an SVG `M … L …`
  string. On submit we base64-encode the concatenated SVG source (not a
  real PNG) and send it as `signaturePngBase64`. The API accepts any
  base64 blob today and re-renders the paths on the server for the
  receipt. A future task can swap in a true PNG encoder if the receipt
  format requires it.
- Submit requires: signer name (≥ 2 chars), accepted terms, at least one
  stroke, **and** every box counted. The latter is a defensive check —
  the Count screen's "Gå til godkendelse" button already gates on this.
- Success → `router.replace("/(tabs)/pickups")` with an Alert showing
  the receipt id + formatted total units.

## React Query key map

| Key | Owner | Invalidated by |
|-----|-------|----------------|
| `["today"]` | `useToday` | `useSignOff.onSuccess`, notifications push |
| `["alarms", filter]` | `useAlarms(filter)` | `useRemoteReset.onSuccess`, `useCreateCase.onSuccess` |
| `["alarms", "detail", id]` | `useAlarm(id)` | `useRemoteReset.onSuccess`, manual refresh |
| `["pickups", "detail", id]` | `usePickup(id)` | `useSignOff.onSuccess` |
| `["pickups", "counts", id]` | `usePickupCounts(id)` | `useSaveCounts.onSuccess` (via `setQueryData`) |

## Known deferrals

- BeVietnamPro TTFs — fonts fall back to system until the real files
  ship.
- `eas.projectId` + per-env `msalClientId` are placeholders.
- True PNG signature encoding (Skia or server-side rasterisation).
- `expo-image-picker` is wired in package.json but not yet used — SCR-014
  still uses local IDs.
