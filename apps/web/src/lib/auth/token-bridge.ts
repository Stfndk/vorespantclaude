"use client";

/**
 * A tiny module-scoped bridge that lets non-React code (the fetch helper in
 * `notifications-api.ts`, for instance) obtain an access token without
 * having to call a React hook.
 *
 * The bridge is set once from a React effect by the nearest
 * {@link AuthProvider} mount, after which any caller can invoke
 * {@link acquireTokenThroughBridge}. If no consumer has registered yet,
 * calls reject with `not-initialised` — the proxyFetch caller surfaces
 * this as a generic failure, and the user's next navigation rewires the
 * bridge.
 *
 * This avoids weaving a `TokenFetcher` prop through every API function — a
 * pragmatic tradeoff for a code path that is always called from inside the
 * React tree at runtime.
 */

let provider: (() => Promise<string>) | null = null;

/** Register the access-token fetcher. Called from a React effect. */
export function registerTokenFetcher(fetcher: () => Promise<string>): void {
  provider = fetcher;
}

/** Clear the registration. Called on unmount / sign-out. */
export function clearTokenFetcher(): void {
  provider = null;
}

/**
 * Call the registered fetcher. Returns `null` (rather than throwing) when
 * nobody is signed in so callers can fall back to anonymous requests —
 * this is important for the store notifications inbox, which is always
 * authenticated but the mount-order can race on hard refreshes.
 *
 * Any error from the fetcher (e.g. `InteractionRequiredAuthError` causing
 * a redirect) is propagated unchanged so the browser navigation kicks in.
 */
export async function acquireTokenThroughBridge(): Promise<string | null> {
  if (!provider) return null;
  return provider();
}
