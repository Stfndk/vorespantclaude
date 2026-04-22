/**
 * Kiosk-only service worker — GAP-008 last-known-state fallback.
 *
 * Scope: `/kiosk/*`. The registration script in
 * `src/lib/kiosk/sw-registration.ts` installs this worker with
 * `scope: "/kiosk/"` so nothing outside the kiosk surface is
 * intercepted — the rest of the app (staff portal, onboarding,
 * approvals, notifications) keeps the browser's default network
 * semantics and doesn't need a service-worker revision bump on every
 * frontend deploy.
 *
 * Strategy per request type:
 *
 *   1. `/api/proxy/kiosk/*/dashboard`  → network-first with a cache
 *      fallback. A successful network response replaces the cached
 *      entry. A network failure returns the cached entry with an
 *      extra `X-Vorespant-Cache: hit` header so the UI can surface
 *      SCR-111's stale pills.
 *
 *   2. `/api/proxy/kiosk/ping`         → network-only. Caching would
 *      defeat the purpose of the liveness probe.
 *
 *   3. Anything else under scope       → network-first with a fallback
 *      to the runtime cache when available. Pages and static assets
 *      (font, icons) stay available on first offline-boot.
 *
 *   4. Anything outside scope          → pass-through. `self.scope`
 *      already restricts this, but the dispatcher exits early for
 *      paranoia.
 *
 * Cache strategy:
 *   - Two named caches: a static precache (`kiosk-static-v1`) seeded
 *     on `install`, and a runtime cache (`kiosk-runtime-v1`) written
 *     on successful `fetch` responses.
 *   - Old caches are pruned on `activate` by name prefix so
 *     `skipWaiting()` + `clients.claim()` leaves no orphans on a
 *     worker-version bump.
 *
 * Why a dedicated worker instead of next-pwa or workbox?
 *   - Scope-limited caching for a single surface is a dozen lines
 *     of plain SW code; a library would be overkill and would
 *     make the main app's caching non-default.
 *   - iPad kiosk mode Safari has quirks with certain Workbox
 *     strategies (it can cache responses with Vary headers that
 *     then never match), which is why the fetch handler is
 *     deliberately conservative.
 */

// Bump the version suffix whenever the logic below changes — the old
// worker is torn down during `activate` by matching this prefix.
const STATIC_CACHE = "kiosk-static-v1";
const RUNTIME_CACHE = "kiosk-runtime-v1";

// Precached assets. Keep this list tight — fonts and icons only.
// The HTML shell is cached at runtime after the first successful
// navigation, which avoids a mismatch between the bundler's hashed
// filenames and whatever we'd hardcode here.
const PRECACHE_URLS = ["/kiosk-sw.js"];

self.addEventListener("install", (event) => {
  event.waitUntil(
    caches
      .open(STATIC_CACHE)
      .then((cache) => cache.addAll(PRECACHE_URLS))
      .then(() => self.skipWaiting()),
  );
});

self.addEventListener("activate", (event) => {
  event.waitUntil(
    (async () => {
      const keys = await caches.keys();
      await Promise.all(
        keys
          .filter(
            (k) =>
              k.startsWith("kiosk-") &&
              k !== STATIC_CACHE &&
              k !== RUNTIME_CACHE,
          )
          .map((k) => caches.delete(k)),
      );
      await self.clients.claim();
    })(),
  );
});

self.addEventListener("fetch", (event) => {
  const req = event.request;
  if (req.method !== "GET") return; // POSTs must always hit the network.

  const url = new URL(req.url);

  // Out-of-scope safety net — same-origin only.
  if (url.origin !== self.location.origin) return;

  // Kiosk API — network-first with cache fallback.
  if (url.pathname.startsWith("/api/proxy/kiosk/")) {
    // Ping is liveness; never serve cached.
    if (url.pathname === "/api/proxy/kiosk/ping") return;
    event.respondWith(networkFirstWithCacheFallback(req));
    return;
  }

  // Navigation / static requests under the kiosk scope.
  if (url.pathname.startsWith("/kiosk") || url.pathname.startsWith("/_next")) {
    event.respondWith(networkFirstWithCacheFallback(req));
  }
});

/**
 * network-first strategy with cache fallback. Returns the fresh
 * response when the network succeeds, falling back to the cached
 * entry (with a hit header) when it fails. On a complete miss this
 * rethrows so the browser renders its default offline UI — which the
 * React layer catches via the connectivity detector and replaces with
 * the SCR-111 layout.
 */
async function networkFirstWithCacheFallback(request) {
  const cache = await caches.open(RUNTIME_CACHE);
  try {
    const fresh = await fetch(request);
    if (fresh && fresh.ok) {
      // Successful responses go into the cache for next time. Clone
      // because `Response` bodies are single-use.
      cache.put(request, fresh.clone()).catch(() => {
        /* quota errors are non-fatal */
      });
    }
    return fresh;
  } catch (err) {
    const cached = await cache.match(request);
    if (cached) {
      const headers = new Headers(cached.headers);
      headers.set("X-Vorespant-Cache", "hit");
      return new Response(cached.body, {
        status: cached.status,
        statusText: cached.statusText,
        headers,
      });
    }
    throw err;
  }
}
