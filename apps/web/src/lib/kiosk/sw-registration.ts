"use client";

/**
 * Service worker registration helper for the kiosk surface.
 *
 * The SW file lives at `/kiosk-sw.js` and is scoped to `/kiosk/` so it
 * intercepts only the tablet surface — the rest of the app keeps the
 * browser's default network semantics. See `public/kiosk-sw.js` for the
 * actual cache strategy.
 *
 * Call {@link registerKioskServiceWorker} from the kiosk layout's
 * `useEffect`. It's a no-op when service workers aren't available
 * (e.g. Jest/Vitest, SSR, older Safari) and in development by default
 * because HMR + a caching SW is a footgun.
 */

const SW_URL = "/kiosk-sw.js";
const SW_SCOPE = "/kiosk/";

export interface RegisterOptions {
  /**
   * Force registration even in `process.env.NODE_ENV === "development"`.
   * Default `false` — dev mode unregisters to keep HMR clean.
   */
  enableInDev?: boolean;
}

/**
 * Register the kiosk service worker. Swallows errors so a failed
 * registration never blocks the UI — the page still works without the
 * SW, just without the last-known-state fallback.
 */
export async function registerKioskServiceWorker(
  opts: RegisterOptions = {},
): Promise<ServiceWorkerRegistration | null> {
  if (typeof window === "undefined") return null;
  if (!("serviceWorker" in navigator)) return null;

  const isDev = process.env.NODE_ENV !== "production";
  if (isDev && !opts.enableInDev) {
    // In dev the HMR/bundler hashing conflicts with aggressive caching,
    // so actively tear down any leftover worker from a previous session.
    await unregisterKioskServiceWorker();
    return null;
  }

  try {
    return await navigator.serviceWorker.register(SW_URL, { scope: SW_SCOPE });
  } catch (err) {
    // Non-fatal — kiosk continues with the normal network path.
    // eslint-disable-next-line no-console
    console.warn("[kiosk] service worker registration failed", err);
    return null;
  }
}

/**
 * Unregister every service worker whose scope covers `/kiosk/`. Used in
 * dev mode and available for the activation-reset flow that wipes local
 * state when a tablet is re-paired.
 */
export async function unregisterKioskServiceWorker(): Promise<void> {
  if (typeof window === "undefined") return;
  if (!("serviceWorker" in navigator)) return;

  try {
    const regs = await navigator.serviceWorker.getRegistrations();
    await Promise.all(
      regs
        .filter((r) => r.scope.includes("/kiosk"))
        .map((r) => r.unregister().catch(() => false)),
    );
  } catch {
    /* ignore */
  }
}
