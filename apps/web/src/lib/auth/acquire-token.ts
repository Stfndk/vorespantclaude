"use client";

import {
  InteractionRequiredAuthError,
  type AccountInfo,
  type AuthenticationResult,
  type IPublicClientApplication,
} from "@azure/msal-browser";
import { apiScopes } from "./scopes";
import type { Persona } from "./personas";

/**
 * Shape returned by {@link acquireAccessToken}. Callers normally only use
 * `accessToken`, but the `account` is occasionally useful (for setting
 * `activeAccount` after a switch).
 */
export interface AcquiredToken {
  accessToken: string;
  account: AccountInfo;
  /** When the token stops being valid, as an epoch-ms number. */
  expiresOn: number;
}

/**
 * Acquire an access token for the backend API from the MSAL cache.
 *
 * Tries `acquireTokenSilent` first. When that fails with
 * `InteractionRequiredAuthError` — typically because the user's session
 * expired, consent was withdrawn, or MFA must be re-collected — we fall back
 * to `acquireTokenRedirect`, which navigates away to Entra and returns via
 * `/auth-redirect`.
 *
 * @param msal    - The persona-scoped PublicClientApplication.
 * @param persona - The persona, used to pick the right API scope set.
 * @param account - The account to use; typically the active account.
 * @param scopes  - Optional narrower scope set. Defaults to `apiScopes(persona)`.
 *
 * @throws {InteractionRequiredAuthError} after initiating a redirect — the
 *   browser navigates away so the thrown promise will never resolve, but
 *   callers should treat the call as never-returning.
 */
export async function acquireAccessToken(
  msal: IPublicClientApplication,
  persona: Persona,
  account: AccountInfo,
  scopes?: readonly string[],
): Promise<AcquiredToken> {
  const requested = scopes ?? apiScopes(persona);
  try {
    const result = await msal.acquireTokenSilent({
      scopes: requested as string[],
      account,
    });
    return toAcquired(result, account);
  } catch (err) {
    if (err instanceof InteractionRequiredAuthError) {
      // Fall through to interactive flow. Redirect instead of popup — popups
      // are blocked by default in most corporate MDM profiles.
      await msal.acquireTokenRedirect({
        scopes: requested as string[],
        account,
      });
      // `acquireTokenRedirect` navigates; control never returns here.
      throw err;
    }
    throw err;
  }
}

function toAcquired(result: AuthenticationResult, fallbackAccount: AccountInfo): AcquiredToken {
  return {
    accessToken: result.accessToken,
    account: result.account ?? fallbackAccount,
    expiresOn: result.expiresOn?.getTime() ?? Date.now(),
  };
}
