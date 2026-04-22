"use client";

import { MsalProvider } from "@azure/msal-react";
import {
  type IPublicClientApplication,
  type EventMessage,
  EventType,
  type AuthenticationResult,
} from "@azure/msal-browser";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { getMsalInstance } from "./msal-instance";
import type { Persona } from "./personas";
import { acquireAccessToken } from "./acquire-token";
import { clearTokenFetcher, registerTokenFetcher } from "./token-bridge";

/**
 * Props for {@link AuthProvider}.
 */
export interface AuthProviderProps {
  /**
   * Which tenant/persona to boot. For route groups that are role-specific
   * (e.g. `(drs)/admin`) this should be `"staff"`; everything under
   * `(store)` / `(hq)` / `(regional)` uses `"store"`. The login page is
   * special-cased inside {@link AuthProvider} and mounts both providers
   * through a different route.
   *
   * @defaultValue `"store"`
   */
  persona?: Persona;
  children: ReactNode;
}

/**
 * Top-level auth provider. Creates a persona-scoped MSAL instance, runs
 * `initialize()` + `handleRedirectPromise()`, wires up a LOGIN_SUCCESS event
 * listener that sets the active account, then hands off to
 * {@link MsalProvider} from `@azure/msal-react`.
 *
 * ### Why initialise in an effect
 *
 * `new PublicClientApplication(config)` is safe at module load, but
 * `initialize()` and `handleRedirectPromise()` both touch `window.location`
 * and `sessionStorage`. Running them inside `useEffect` guarantees they fire
 * only in the browser, never during SSR / static prerendering.
 *
 * ### Why suspend children until initialised
 *
 * Child components often call `useMsal().instance.acquireTokenSilent` in
 * their first render. If we rendered them before `initialize()` resolved,
 * MSAL would throw a "not-initialized" error in development and misbehave in
 * production. A quick loading screen keeps the surface consistent.
 */
export function AuthProvider({ persona = "store", children }: AuthProviderProps) {
  const [ready, setReady] = useState(false);
  const instanceRef = useRef<IPublicClientApplication | null>(null);

  // Create the instance eagerly so `useMsal` callers downstream see a stable
  // reference. `getMsalInstance` is memoised per persona inside the module.
  const instance = useMemo(() => {
    const msal = getMsalInstance(persona);
    instanceRef.current = msal;
    return msal;
  }, [persona]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      await instance.initialize();
      const result = await instance.handleRedirectPromise();
      if (result?.account) {
        instance.setActiveAccount(result.account);
      } else {
        // When returning to a cached session (refresh on an authed page), pick
        // up the first cached account so `useActiveAccount` resolves.
        const cached = instance.getAllAccounts();
        if (cached.length > 0 && !instance.getActiveAccount()) {
          instance.setActiveAccount(cached[0]);
        }
      }
      if (!cancelled) setReady(true);
    })().catch((err) => {
      // If initialise blows up we still render children so consumers can
      // show their own error states. Surface the error via the console so
      // Application Insights' unhandled-error sink catches it.
      // eslint-disable-next-line no-console
      console.error("[AuthProvider] MSAL initialisation failed", err);
      if (!cancelled) setReady(true);
    });
    return () => {
      cancelled = true;
    };
  }, [instance]);

  // Register the token-bridge so non-React fetch helpers can acquire tokens
  // without needing to call `useMsal` directly. Must run after `initialize()`.
  useEffect(() => {
    if (!ready) return;
    registerTokenFetcher(async () => {
      const active = instance.getActiveAccount();
      if (!active) throw new Error("not-signed-in");
      const { accessToken } = await acquireAccessToken(instance, persona, active);
      return accessToken;
    });
    return () => clearTokenFetcher();
  }, [ready, instance, persona]);

  // Set active account on LOGIN_SUCCESS so post-login navigations see it
  // immediately without waiting for a full page cycle.
  useEffect(() => {
    const callbackId = instance.addEventCallback((message: EventMessage) => {
      if (
        (message.eventType === EventType.LOGIN_SUCCESS ||
          message.eventType === EventType.ACQUIRE_TOKEN_SUCCESS) &&
        message.payload
      ) {
        const payload = message.payload as AuthenticationResult;
        if (payload.account) {
          instance.setActiveAccount(payload.account);
        }
      }
    });
    return () => {
      if (callbackId) instance.removeEventCallback(callbackId);
    };
  }, [instance]);

  if (!ready) {
    // Keep this very small — it shouldn't flash in the common (cached-session)
    // case because `initialize()` resolves within a tick.
    return (
      <div
        role="status"
        aria-live="polite"
        className="flex min-h-[60vh] items-center justify-center text-drs-gray"
      >
        <span className="sr-only">Indlæser</span>
      </div>
    );
  }

  return <MsalProvider instance={instance}>{children}</MsalProvider>;
}
