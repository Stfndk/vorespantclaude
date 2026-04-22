# Admin flows — Onboarding, Approvals, Notification preferences

This document covers the three administrative surfaces that landed with
COMP-002 TASK-006: the four-step onboarding wizard (JRN-006), the approvals
inbox + detail flow (JRN-007 / GAP-001), and the notification preferences
matrix (GAP-007).

## Onboarding wizard — SCR-050..053

**Entry:** A store-persona user lands on `/onboarding/cvr` either by direct
navigation after signup or because the `RequireAuth` guard detected they
have no store claim yet. The `(onboarding)` layout applies a DRS-green
gradient shell, wraps everything in `RequireAuth` with
`predicate={isStorePersona}`, and imposes no secondary role gate — a user
without a store claim is precisely who this wizard is for.

**State:** Every slice of wizard state lives in a Zustand store
(`src/lib/onboarding/store.ts`) persisted to `sessionStorage` under
`vorespant.onboarding.v1`. Session storage (not local) is deliberate — if
the user closes the tab, the flow starts over; but a browser refresh
mid-flow is safe. The store exposes an `OnboardingActions` interface so
each screen mutates exactly one slice and `deriveOnboardingStep(state)`
computes the canonical "what step am I on" string.

**Step 1 — CVR lookup (`/onboarding/cvr`):** Zod-validates an 8-digit CVR
number, strips whitespace, and hits `GET /api/v1/profile/onboarding/cvr/{cvr}`
via the `/api/proxy/profile/*` proxy. The API returns a normalised
`CvrLookupResult` that includes a Navision match pill — when
`navisionCustomerId` is null, the UI highlights "Ikke registreret endnu"
and warns that Tomra Service Group must activate RVM sync before
production use. 404 from the backend surfaces a Danish error toast.

**Step 2 — Store profile (`/onboarding/profile`):** User picks a retail
chain from a fixed list (`coop | salling | lidl | aldi | rema | dsg | other`),
enters display name / contact e-mail / opening hours / optional phone, and
toggles one or more RVM models (T9 / T63 / T70 / T90). Validation is
inline via Zod `safeParse`; display name pre-fills from the CVR lookup.

**Step 3 — Staff invites (`/onboarding/staff`):** Optional. User adds
colleagues to invite with name + e-mail + role
(`Butikspersonale | Købmand | Butikschef`). Each invite fires a
`POST /api/v1/profile/onboarding/staff/invite` but is also stored locally
— the backend currently returns **501 Not Implemented** because
`COMP-007 TASK-002` (Microsoft Graph workforce-invite adapter) hasn't
landed. `OnboardingNotImplementedError` in
`src/lib/onboarding/onboarding-api.ts` is the sentinel that lets the UI
distinguish "under udvikling" from real failures. Duplicate-email guard
is client-side — the server would also reject it, but saving the round
trip keeps the experience snappy.

**Step 4 — Complete (`/onboarding/complete`):** Shows a resumé of the
captured state, an "Under udvikling" orange banner (until the backend
endpoint returns 200), and a CTA to continue to `/store`. "Start forfra"
wipes the Zustand store via `reset()`. The `markCompleted()` flag remains
true once set so the user can't replay the wizard by navigating back.

**Testing:** `tests/lib/onboarding-store.test.ts` exercises every pure
state transition and the `deriveOnboardingStep` matrix. Integration
coverage of the full wizard is deferred to Playwright once the backend
stub returns 200.

---

## Approvals — SCR-060 (inbox) + SCR-061 (detail)

Approvals route user requests that need manager sign-off. The canonical
trigger today is the **GAP-001 deposit-variance gate**: when a visit's
actual refund deviates from the expected amount by more than ±10%, the
server raises an approval with `kind: "deposit-variance"` metadata in
`detail`. Købmand or higher can approve/reject; the original raiser can
withdraw.

### SCR-060 — inbox (`/store/approvals`)

**Data:** `usePendingApprovals(limit=50)` with a 20-second stale time
reads from the `/api/v1/approvals/pending` endpoint through the shared
`forwardToApi` proxy. The response is a `ApprovalListPage` with
`{ items, summary }`.

**Role gating:** Butiksmedarbejder and Butikschef see an informational
note ("Du kan se dine egne godkendelser, men det er købmanden eller
butikschefen, der tager beslutningen") instead of a hard 403 — many
approvals are raised by these roles and they deserve visibility. Nav
gate in `src/lib/shell/nav-config.ts` is `storeRoleAtLeast("Butikschef")`
which covers everyone who can usefully read the inbox.

**Variance pill:** Each row's left border is DRS-green unless
`approvalVariance(approval)?.exceedsThreshold` is true, in which case it
flips to DRS-orange and gets a "±10% overskredet" pill on the right.
This lets a Købmand scan for outliers without opening every row.

### SCR-061 — detail + decision (`/store/approvals/[id]`)

**Cache-first read:** The detail page pulls its approval directly from
`usePendingApprovals()`'s cached list — there is no per-id endpoint on
the backend, and drilling from the inbox is the common entry path. If
the user deep-links and the cache is cold, the list query refetches and
the row is found on return.

**Variance banner:** `parseApprovalVariance(approval.detail)` returns a
typed `ApprovalVariance` when the detail blob is GAP-001 metadata. The
banner shows a three-card `<dl>` — Forventet / Registreret / Difference
(signed) — and formats DKK + percent via the Danish `Intl.NumberFormat`
helpers in `src/lib/approvals-format.ts`. Negative percents render with
a U+2212 minus sign (not a hyphen) to match DRS brand typography.

**Decision flow:** Three mutations — `useApproveApproval`,
`useRejectApproval`, `useWithdrawApproval` — share an optimistic-update
handler built in `buildOptimisticDecisionHandlers(qc)`. The handler:

1. Cancels in-flight pending queries so a race can't overwrite our snapshot.
2. Snapshots the cache entry for `["approvals","pending"]`.
3. Filters the decided row out of the list and decrements `summary.pendingCount`.
4. On error, restores the snapshot.
5. On settle (success or error), invalidates the pending query to re-sync.

Rejecting requires a note (client-side check before the PUT). Withdrawing
is only visible when `claims.oid === approval.raisedByUserId`.

**Testing:** `tests/lib/approvals-format.test.ts` locks down every
branch of `parseApprovalVariance`, `formatDkk`, `formatPercent`, and
`formatApprovalAge`. End-to-end coverage of the decision mutations is
deferred to Playwright.

---

## Notification preferences — SCR-101 (GAP-007)

**Route:** `/{store|regional|hq}/notifications/preferences` — three
identical page shells, each wrapped by its own route-group layout
(`RequireAuth` + `AppShell`) and rendering the same
`<PreferencesMatrix />` client component. Preferences are user-scoped on
the server, not role-scoped, so the matrix looks the same across portals
— only the categories that actually produce events for that user will
ever generate inbox rows.

**Categories (frozen order):**
`alarmer → godkendelser → afhentninger → service → personale → rapporter`.
Defined in `NOTIFICATION_PREFERENCE_CATEGORIES` in
`src/types/notifications.ts` and mirrored by the C# constants the
server emits.

**Columns per row:**

1. **Master toggle** — custom switch bound to `enabled`. When off, the
   rest of the row is visually and functionally disabled.
2. **Channels** — three checkboxes (`email | sms | push`). The `inapp`
   channel is not user-editable; the Save handler forces it into the
   payload whenever `enabled` is true, matching the server contract.
3. **Minimum severity** — `info | warning | critical`, controls the
   floor below which events for this category are silently dropped.
4. **Quiet hours** — two `<input type="time">` elements with an en-dash
   separator. Both-or-neither invariant: the server rejects a one-sided
   payload with 422, and the client re-asserts before hitting the wire
   so the user sees the inline error first. Format is `HH:mm` in
   Europe/Copenhagen; the server applies the window to event dispatch.

**Padding missing categories:** `padMatrix(remote)` projects the server
list onto the frozen category order. If the server returns four rows,
the two missing categories get default values (`enabled: true`,
`channels: ["inapp"]`, `minimumSeverity: "info"`, quiet hours null) so
the UI always renders six rows.

**Dirty tracking:** `JSON.stringify(rows) !== JSON.stringify(baseline)`
— fine because the payloads are small and stable-shaped. Save button is
disabled until the matrix is dirty.

**Save:** Single-shot bulk update via `useUpdateNotificationPreferences`
→ `PUT /api/v1/notifications/preferences` with `{preferences: [...]}`.
Server returns the canonical list; the mutation's `onSuccess` writes it
directly into the query cache so the baseline updates without a refetch.

**Validation before PUT:**

- Both-or-neither quiet hours (field error).
- HH:mm regex for any set quiet-hours input (field error).

Either violation surfaces inline on the affected row and short-circuits
the save with a toast.

**Testing:** `tests/components/PreferencesMatrix.test.tsx` covers the
six-row invariant, the padding behaviour, master-toggle disables, the
quiet-hours invariant, and the payload normalisation on save.

---

## Known limitations

- **Backend 501 on onboarding submit:** `POST /profile/onboarding` and
  `/staff/invite` return 501 until COMP-007 TASK-002 lands the Graph
  adapter. The wizard still lets the user finish; `OnboardingNotImplementedError`
  surfaces a friendly "under udvikling" toast on the completion screen.
- **No per-id approval endpoint:** SCR-061 reads from the pending list
  cache. A direct deep-link after cache eviction will refetch the list,
  which is fine for the expected volume (<50 pending approvals per
  store at steady state).
- **Notifications proxy prefix drift:** The existing
  `/api/proxy/notifications/*` route forwards to `/api/notifications/*`
  (legacy), while the newer approvals/profile proxies use `/api/v1/*`.
  The preferences endpoint lives at `/api/notifications/preferences` on
  that proxy today; if the backend moves to `/api/v1/notifications/*`
  we'll update the proxy in one place. Flagged as a follow-up in the
  ledger notes.

## Related files

- `apps/web/src/lib/onboarding/{store,onboarding-api}.ts`
- `apps/web/src/lib/approvals-api.ts`, `apps/web/src/lib/approvals-format.ts`
- `apps/web/src/lib/notification-preferences-api.ts`
- `apps/web/src/hooks/use-onboarding.ts`, `use-approvals.ts`,
  `use-notification-preferences.ts`
- `apps/web/src/components/onboarding/WizardStepper.tsx`
- `apps/web/src/components/notifications/PreferencesMatrix.tsx`
- `apps/web/app/onboarding/**`
- `apps/web/app/(store)/store/approvals/**`
- `apps/web/app/(store|regional|hq)/.../notifications/preferences/page.tsx`
