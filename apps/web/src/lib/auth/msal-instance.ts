"use client";

import { PublicClientApplication, type IPublicClientApplication } from "@azure/msal-browser";
import { buildMsalConfig, readMsalConfigEnv } from "./msal-config";
import type { Persona } from "./personas";

/**
 * Singleton MSAL instance per persona. MSAL keeps state in sessionStorage +
 * an internal cache — instantiating twice in the same tab creates cache
 * drift + multiple `acquireTokenSilent` races that duplicate the work.
 *
 * We create lazily because MSAL uses the DOM (for BroadcastChannel + storage
 * access), which is not available during SSR. Server-rendered layouts import
 * this module safely as long as they don't call `getMsalInstance` eagerly.
 */
const instances = new Map<Persona, IPublicClientApplication>();

/**
 * Fetch-or-create the MSAL instance for a persona. The caller is responsible
 * for `await msal.initialize()` before first interactive use — `AuthProvider`
 * does this inside a `useEffect`.
 *
 * @throws Error if called from a non-browser environment.
 */
export function getMsalInstance(persona: Persona): IPublicClientApplication {
  if (typeof window === "undefined") {
    throw new Error("[msal-instance] MSAL is not available during SSR. Call from a 'use client' component only.");
  }
  const existing = instances.get(persona);
  if (existing) return existing;

  const env = readMsalConfigEnv();
  const config = buildMsalConfig(persona, env);
  const msal = new PublicClientApplication(config);
  instances.set(persona, msal);
  return msal;
}

/**
 * Reset all instances. Used in tests between cases so one test's MSAL state
 * doesn't bleed into the next. Not called in application code.
 */
export function __resetMsalInstancesForTesting(): void {
  instances.clear();
}
