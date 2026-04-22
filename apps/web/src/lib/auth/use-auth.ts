"use client";

import { useMsal, useIsAuthenticated } from "@azure/msal-react";
import { useCallback, useMemo } from "react";
import type { AccountInfo } from "@azure/msal-browser";
import { acquireAccessToken } from "./acquire-token";
import { decodeAccessTokenClaims, type TokenClaims } from "./token-claims";
import { encodePersonaState, personaFromIssuer, type Persona } from "./personas";
import { defaultLoginScopes } from "./scopes";
import { getMsalInstance } from "./msal-instance";

/**
 * Returns the MSAL active account, or `null` if nobody is signed in. This is
 * the hook most UI code reaches for — it avoids importing MSAL types at
 * call sites.
 */
export function useActiveAccount(): AccountInfo | null {
  const { instance } = useMsal();
  return instance.getActiveAccount() ?? null;
}

/** Convenience: `true` when a user is signed in. */
export function useIsSignedIn(): boolean {
  return useIsAuthenticated();
}

/**
 * Return the decoded claims from the active account's ID token. Returns
 * `null` when no-one is signed in or the token is unexpectedly malformed.
 *
 * @remarks
 * We read the id-token claims (not the access token) so this is available
 * without a fresh `acquireTokenSilent` call — sufficient for UI routing but
 * not for API authorisation.
 */
export function useTokenClaims(): TokenClaims | null {
  const account = useActiveAccount();
  return useMemo(() => {
    if (!account?.idToken) return null;
    const claims = decodeAccessTokenClaims(account.idToken);
    // External ID issues id tokens that do not always carry `iss` in a form
    // we can parse. Fall back to `environment` on the account record so
    // persona detection still works.
    if (claims && !claims.persona) {
      return {
        ...claims,
        persona: personaFromIssuer(account.environment) ?? null,
      };
    }
    return claims;
  }, [account]);
}

/** Returns the list of roles from the active account's token. */
export function useRoles(): readonly string[] {
  const claims = useTokenClaims();
  return claims?.roles ?? [];
}

/**
 * Hook returning an imperative `login(persona, returnUrl?)` function.
 *
 * Triggers an MSAL redirect — the browser navigates to Entra, does MFA if
 * required, and returns to `/auth-redirect` with the persona + returnUrl
 * round-tripped via the MSAL `state` parameter.
 *
 * @remarks
 * The login target is the persona passed to the callback, **not** the persona
 * of the currently-mounted `AuthProvider`. We look the right MSAL instance up
 * via {@link getMsalInstance} so the login page — which is mounted under the
 * `(auth)` route group with the store-persona provider — can still initiate
 * a staff-tenant login and vice versa.
 */
export function useLogin(): (persona: Persona, returnUrl?: string | null) => Promise<void> {
  return useCallback(async (persona, returnUrl) => {
    const instance = getMsalInstance(persona);
    // Safe to call initialize() multiple times — MSAL deduplicates after the
    // first call. Cheaper than checking `inProgress` state from outside React.
    await instance.initialize();
    await instance.loginRedirect({
      scopes: defaultLoginScopes(persona) as string[],
      state: encodePersonaState(persona, returnUrl),
      prompt: "select_account",
    });
  }, []);
}

/** Hook returning an imperative `logout()` function. Clears MSAL + navigates to Entra end-session. */
export function useLogout(): () => Promise<void> {
  const { instance } = useMsal();
  return useCallback(async () => {
    await instance.logoutRedirect({
      // Where Entra sends the user after end-session; must match the
      // `postLogoutRedirectUri` registered on the app registration.
      postLogoutRedirectUri: undefined,
    });
  }, [instance]);
}

/**
 * Hook returning `() => Promise<string>` that resolves to a fresh access
 * token for the active account. Use from data-fetching code — the returned
 * promise is short-lived and the token lives in memory only.
 *
 * When nobody is signed in, the returned function rejects. Callers should
 * guard with {@link useIsSignedIn} or handle the rejection by redirecting
 * to `/login`.
 */
export function useAcquireAccessToken(): () => Promise<string> {
  const { instance } = useMsal();
  const account = useActiveAccount();
  const claims = useTokenClaims();

  return useCallback(async () => {
    if (!account) throw new Error("not-signed-in");
    const persona = claims?.persona ?? "store";
    const { accessToken } = await acquireAccessToken(instance, persona, account);
    return accessToken;
  }, [instance, account, claims]);
}
