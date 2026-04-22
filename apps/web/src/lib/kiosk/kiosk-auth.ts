"use client";

import type { KioskDeviceToken } from "@/types/kiosk";

/**
 * Kiosk token storage + rotation helper.
 *
 * The kiosk surface is locked-down and device-bound — it never sees a
 * user-level MSAL token. Instead, on first boot a technician enters an
 * activation code that exchanges for a long-lived
 * {@link KioskDeviceToken}. We persist it in **localStorage** (not
 * sessionStorage, which the rest of the app uses) so a tablet
 * power-cycle doesn't blow the device state away.
 *
 * The single responsibility here is disciplined token lifecycle:
 *   - Read a token from storage (with a JSON-shape guard).
 *   - Write a token after bootstrap/refresh.
 *   - Clear a token when the server revokes it.
 *   - Check whether a token is close to expiry so the caller can
 *     trigger a refresh ahead of time.
 *
 * Everything else — the activation UI, the bootstrap/refresh network
 * calls, the offline-cache — lives in its own module. Keeping the
 * storage layer this narrow means tests can stub `localStorage` once
 * and exercise the real logic without React noise.
 */

const STORAGE_KEY = "vorespant.kiosk.device.v1";

/** How close to expiry is "close enough to rotate now". 2 hours. */
const REFRESH_THRESHOLD_MS = 2 * 60 * 60 * 1000;

/**
 * Read the persisted token from localStorage. Returns `null` if nothing
 * is stored, the stored payload is malformed, or the store is
 * unavailable (e.g. SSR, private-mode Safari quota).
 */
export function readKioskToken(): KioskDeviceToken | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<KioskDeviceToken>;
    if (
      typeof parsed?.token !== "string" ||
      typeof parsed?.expiresUtc !== "string" ||
      typeof parsed?.storeId !== "string" ||
      typeof parsed?.deviceId !== "string"
    ) {
      return null;
    }
    return parsed as KioskDeviceToken;
  } catch {
    return null;
  }
}

/** Persist a freshly issued or refreshed token. */
export function writeKioskToken(token: KioskDeviceToken): void {
  if (typeof window === "undefined") return;
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(token));
  } catch {
    // Storage may be full or denied; the UI will degrade to the
    // activation flow on next read.
  }
}

/** Wipe the persisted token. Called when refresh returns 401. */
export function clearKioskToken(): void {
  if (typeof window === "undefined") return;
  try {
    window.localStorage.removeItem(STORAGE_KEY);
  } catch {
    /* ignore */
  }
}

/**
 * Predicate: is the given token within {@link REFRESH_THRESHOLD_MS} of
 * its expiry? Returns `true` for already-expired tokens, and for tokens
 * with unparseable expiry timestamps (defensive — better to rotate
 * than to stamp an invalid request).
 *
 * @param token  the token to inspect.
 * @param now    optional clock override for determinism in tests.
 */
export function shouldRefreshKioskToken(
  token: KioskDeviceToken | null,
  now: Date = new Date(),
): boolean {
  if (!token) return false;
  const expiry = Date.parse(token.expiresUtc);
  if (!Number.isFinite(expiry)) return true;
  return expiry - now.getTime() <= REFRESH_THRESHOLD_MS;
}

/**
 * Predicate: is the given token outright expired? Used by the kiosk
 * page on mount to decide whether to bootstrap fresh or continue with
 * the stored token.
 */
export function isKioskTokenExpired(
  token: KioskDeviceToken | null,
  now: Date = new Date(),
): boolean {
  if (!token) return true;
  const expiry = Date.parse(token.expiresUtc);
  if (!Number.isFinite(expiry)) return true;
  return expiry <= now.getTime();
}
