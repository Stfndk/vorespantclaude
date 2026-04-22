# Kiosk surface (SCR-110 / SCR-111)

The kiosk is Vores Pant's **wall-mounted, read-only tablet display** for stores.
It shows live RVM health, pending pickups, alarms, messages, and today's totals,
and degrades gracefully to a last-known-state view when the network is down
(GAP-008).

It lives outside the staff portal's route groups so it has its own layout and
auth story — **no MSAL sign-in, no sidebar, no top bar.**

## Route map

| Path                              | File                                         | Purpose                                                                 |
| --------------------------------- | -------------------------------------------- | ----------------------------------------------------------------------- |
| `/kiosk/[storeId]`                | `app/kiosk/[storeId]/page.tsx`               | Live SCR-110 dashboard; auto-swaps to SCR-111 when offline.             |
| `/kiosk/[storeId]/activate`       | `app/kiosk/[storeId]/activate/page.tsx`      | First-boot flow — trade an activation code for a device token.         |
| `/api/proxy/kiosk/**`             | `app/api/proxy/kiosk/[...path]/route.ts`     | Browser → API forwarder for kiosk endpoints (uses `api-proxy` helper).  |

All kiosk routes share a dedicated minimal layout in `app/kiosk/layout.tsx` — no
AppShell, no auth guard — which also registers the scope-limited service worker.

## Authentication

Unlike the rest of the portal, the kiosk tablet is **device-authenticated**, not
user-authenticated. The flow:

1. A technician provisions the tablet in the ops console; the console emits a
   one-time activation code for a specific `storeId`.
2. On first boot the tablet lands on `/kiosk/[storeId]/activate`; the technician
   enters the code.
3. `POST /api/v1/kiosk/auth/device` exchanges the code for a
   `KioskDeviceToken` (JWT + deviceId + expiry), which is persisted to
   `localStorage` under `vorespant.kiosk.device.v1`.
4. Every subsequent request stamps `Authorization: KioskDevice <token>`.
5. Before the token crosses its 2 h refresh threshold
   (`shouldRefreshKioskToken`), the client calls
   `POST /api/v1/kiosk/auth/refresh` to rotate.
6. If refresh returns 401 the cached token is wiped and the user is pushed back
   to the activation screen. There is deliberately **no redirect on dashboard
   fetch 401s** — the tablet should stay on the SCR-111 last-known state and
   wait for rotation rather than bouncing through a login UI no one is there to
   complete.

Token lifecycle helpers live in `src/lib/kiosk/kiosk-auth.ts`.

## Connectivity detector

The **connectivity detector** in `src/lib/kiosk/connectivity.ts` owns the
online/offline state machine. It's a pure module (no React, no DOM) so it
unit-tests cleanly with fake timers.

Every 30 s it fires an HTTP probe at `/api/proxy/kiosk/ping` (configurable via
`pingUrl`). Probes have an 8 s abort timeout. The state transitions:

- **First probe ok** → `status: "online"`, `offlineSince: null`.
- **Probe fails** → `status: "offline"`, `offlineSince` set to the first miss.
- **Subsequent misses** → `status: "offline"`, `offlineSince` **preserved** so
  the banner's "Offline 4 min 12 s" counter keeps climbing.
- **Probe succeeds again** → `status: "online"`, `offlineSince` cleared.

React integration is via `useConnectivity()` in `src/hooks/use-kiosk.ts`, which
uses `useSyncExternalStore` over a ref-counted module singleton so multiple
components share a single detector and a single interval.

`navigator.onLine` is deliberately **not** used — a kiosk can have full Wi-Fi
while the backend or Next.js proxy is down, in which case the tablet should
still show the orange offline banner. Only a real round-trip probe is an honest
signal.

## Dashboard data flow

`useKioskDashboard(storeId)` is a React Query hook:

- `queryKey: ["kiosk", "dashboard", storeId]`
- `staleTime: 30_000`, `refetchInterval: 30_000`, `refetchOnWindowFocus: true`
- `placeholderData: () => readKioskCache(storeId) ?? undefined` — cold mounts
  hydrate from the last-known-state cache so the tablet never shows a spinner.
- `queryFn` calls `fetchKioskDashboard(storeId, token)` and, on success, writes
  the payload to `writeKioskCache(dashboard)` for the next cold start.

The dashboard payload is bundled intentionally on the server — a single
30 s round-trip covers the whole surface, which matters on cellular / 4G
deployments common in convenience stores.

## Last-known-state cache

The cache in `src/lib/kiosk/kiosk-cache.ts` persists the most recent dashboard
payload to `localStorage` keyed by `storeId`
(`vorespant.kiosk.cache.v1:<storeId>`), wrapped in an envelope carrying the
`storedUtc` timestamp.

Read semantics:

- Payload parses as JSON ✓
- Envelope has `storedUtc` + `dashboard` ✓
- Age ≤ 24 h ✓

Anything else → treated as a miss. The 24 h ceiling is deliberate — past that
point the stale pill starts being misleading ("Ældre data · 11:42" from
yesterday is indistinguishable from today at a glance).

## Service worker (GAP-008)

`public/kiosk-sw.js` is registered at `scope: "/kiosk/"` so it intercepts only
the tablet surface. The rest of the portal keeps default network semantics and
doesn't need a SW revision bump on every frontend deploy.

- `kiosk-static-v1` — precache (currently just the SW file itself).
- `kiosk-runtime-v1` — written on every successful `fetch` under scope.
- **Strategy:** network-first with cache fallback. On a network success we
  update the cache; on a network failure we serve the cached copy with an extra
  `X-Vorespant-Cache: hit` header so the UI can show the stale pill.
- **Never cached:** `GET /api/proxy/kiosk/ping` — caching the liveness probe
  defeats its purpose.

Registration is handled by `src/lib/kiosk/sw-registration.ts` from the kiosk
layout's `useEffect`. Dev mode unregisters to keep HMR clean; pass
`enableInDev: true` to override.

## UI composition

| Component           | Role in SCR-110                    | Role in SCR-111                                    |
| ------------------- | ---------------------------------- | -------------------------------------------------- |
| `KioskHeader`       | DRS gradient, store name, clock.   | Same, but beneath the offline banner.              |
| `ConnectivityBanner`| Hidden.                            | Full-width orange stripe with elapsed counter.     |
| `RvmCard`           | Live tiles, colour-coded by status.| Dimmed (70 % opacity); numbers stay visible.       |
| `StalePill`         | Hidden.                            | "Ældre data · HH:mm" above the RVM grid.           |
| `NextPickupCard`    | Driver + ETA + load estimates.     | Same.                                              |
| `AlertCard`         | Active alarms, severity-coded.     | Same.                                              |
| `MessageCard`       | Pinned messages.                   | Same.                                              |
| `SummaryStrip`      | Today's totals strip.              | Same.                                              |
| `HelpCard`          | Hidden.                            | "Hvad gør jeg nu?" card with service desk contact. |
| `PinLock`           | Corner button + `beforeunload`.    | Same.                                              |

## PIN lock

`PinLock` guards navigation out of the kiosk. It:

- Registers a `beforeunload` handler so closing the tab prompts a confirm
  dialog.
- Shows a corner button that opens a 4-digit PIN modal; correct entry calls
  `onUnlock()` (typically a redirect to `/kiosk/[storeId]/activate`).

The PIN default is `0000`. A store-specific PIN provisioning flow is a
follow-up — see known limitations.

## Tests

- `tests/lib/kiosk-connectivity.test.ts` — state machine + Danish duration /
  stale-pill formatters with fake timers.
- `tests/lib/kiosk-cache.test.ts` — 24 h age cap, malformed JSON guard,
  per-store keying.
- `tests/lib/kiosk-auth.test.ts` — token lifecycle, expiry predicates,
  refresh-threshold.

Run the suite locally with `pnpm --filter @vorespant/web test --run`.

## Known limitations (follow-ups beyond TASK-007)

- **Store-specific PIN**: currently hard-coded to `0000`. Real flow needs to
  persist a store-configured PIN delivered by the bootstrap response.
- **Automatic token refresh scheduler**: `shouldRefreshKioskToken` exists but is
  not yet wired to a background interval in the hook. Pairs with the new
  `POST /api/v1/kiosk/auth/refresh` endpoint landing in a follow-up.
- **Service worker precache list**: kept minimal (just the SW file) to avoid
  mismatches with Next.js hashed bundles. First-load offline boot still works
  because the HTML shell is cached on the first successful navigation; what's
  lost is a true cold-cache boot. Revisit if we see real-world cold-start
  failures.
- **`/api/proxy/notifications/[...path]/route.ts` legacy prefix drift** — not a
  kiosk issue, but still flagged from TASK-006 in `admin-flows.md`. Tracked
  separately.
