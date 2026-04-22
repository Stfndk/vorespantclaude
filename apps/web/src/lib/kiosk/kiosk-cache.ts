"use client";

import type { KioskDashboard } from "@/types/kiosk";

/**
 * Last-known-state cache for the kiosk dashboard — GAP-008.
 *
 * When the network drops out, React Query's `placeholderData` keeps the
 * previously-fetched payload on screen for the current session. That
 * handles short blips. But a power-cycled tablet needs to come back up
 * showing the *last* dashboard it saw — not a spinner — while it
 * reestablishes connectivity. That's what this module persists to
 * localStorage for.
 *
 * Contract:
 *   - {@link readKioskCache} returns the last dashboard for a given
 *     store, or null if nothing's stored.
 *   - {@link writeKioskCache} is called whenever a fresh dashboard
 *     arrives. Per-store keys so a kiosk that's been moved between
 *     stores doesn't show stale data from its old location.
 *   - Cache entries are capped at 24 hours old; anything older is
 *     treated as a miss. Beyond 24 h the "Ældre data" pill would be
 *     misleading; better to show an empty state and wait for the probe.
 *
 * Kept tiny on purpose so the tests don't need React or a fake DOM.
 */

const STORAGE_PREFIX = "vorespant.kiosk.cache.v1:";
const MAX_CACHE_AGE_MS = 24 * 60 * 60 * 1000;

/** Envelope stored alongside the dashboard so we can bound the age. */
interface CacheEnvelope {
  storedUtc: string;
  dashboard: KioskDashboard;
}

function keyFor(storeId: string): string {
  return `${STORAGE_PREFIX}${storeId}`;
}

/**
 * Read the cached dashboard for a store. Returns `null` if the cache is
 * empty, malformed, too old, or localStorage is unavailable.
 *
 * @param storeId the store the kiosk is mounted in.
 * @param now     optional clock override for tests.
 */
export function readKioskCache(
  storeId: string,
  now: Date = new Date(),
): KioskDashboard | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = window.localStorage.getItem(keyFor(storeId));
    if (!raw) return null;
    const env = JSON.parse(raw) as Partial<CacheEnvelope>;
    if (typeof env?.storedUtc !== "string" || !env.dashboard) return null;
    const storedAt = Date.parse(env.storedUtc);
    if (!Number.isFinite(storedAt)) return null;
    if (now.getTime() - storedAt > MAX_CACHE_AGE_MS) return null;
    return env.dashboard;
  } catch {
    return null;
  }
}

/**
 * Persist a dashboard as the new last-known-state for its store. Called
 * by the kiosk page on every successful fetch. Silently no-ops on
 * storage errors — the UI stays responsive on the live data we just
 * received, and the cache is a nice-to-have.
 *
 * @param dashboard the payload to persist; `dashboard.storeId` is used
 *                  as the key.
 * @param now       optional clock override for tests.
 */
export function writeKioskCache(
  dashboard: KioskDashboard,
  now: Date = new Date(),
): void {
  if (typeof window === "undefined") return;
  try {
    const env: CacheEnvelope = {
      storedUtc: now.toISOString(),
      dashboard,
    };
    window.localStorage.setItem(keyFor(dashboard.storeId), JSON.stringify(env));
  } catch {
    /* ignore */
  }
}

/** Drop the cache for a store. */
export function clearKioskCache(storeId: string): void {
  if (typeof window === "undefined") return;
  try {
    window.localStorage.removeItem(keyFor(storeId));
  } catch {
    /* ignore */
  }
}
