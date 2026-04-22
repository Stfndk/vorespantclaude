/**
 * Entra External ID (CIAM) PKCE auth client.
 *
 * Flow:
 *   1. `signIn(emailHint?)` opens the Entra hosted login in a system browser
 *      via `expo-auth-session` with a PKCE challenge. The user completes
 *      email + password + MFA inside Entra; the custom policy handles enrol
 *      and challenge, so our native MFA screens (SCR-091/092) are only shown
 *      when the user actively wants to change method via `/mfa-enrol` or the
 *      API flags step-up on a sensitive action.
 *   2. On success, Entra redirects to `vorespant://auth/callback?code=...`;
 *      we exchange the authorization code for an access token + refresh token
 *      against the Entra `/oauth2/v2.0/token` endpoint.
 *   3. `refresh(refreshToken)` exchanges the refresh token for a new
 *      access token. Callers must serialise refreshes — use `RefreshManager`
 *      for single-flight semantics (see `refresh-manager.ts`).
 *
 * Types exported here are also imported by `stores/auth.store.ts` and the
 * React Query interceptor, so keep the surface stable.
 */

import * as AuthSession from "expo-auth-session";
import Constants from "expo-constants";
import { addBreadcrumb, captureError } from "@/lib/telemetry";

/** A completed Entra auth exchange. */
export type AuthSessionTokens = {
  /** Short-lived access token (usually 1 hour). */
  accessToken: string;
  /** Refresh token. Persisted in SecureStore; never logged. */
  refreshToken: string;
  /** Epoch ms at which the access token expires. */
  expiresAt: number;
  /** Entra `oid` claim — stable internal user ID. */
  userId: string;
};

export type AuthConfig = {
  clientId: string;
  authority: string;
  scopes: string[];
  redirectUri: string;
};

/** Shape of the Entra `/oauth2/v2.0/token` response we care about. */
type TokenResponse = {
  access_token: string;
  refresh_token?: string;
  id_token?: string;
  expires_in: number;
  token_type: string;
};

/**
 * Read MSAL configuration from `app.json → extra`. Falls back to
 * `EXPO_PUBLIC_*` env vars for local dev / EAS build-time substitution.
 */
export function getAuthConfig(): AuthConfig {
  const extra = (Constants.expoConfig?.extra ?? {}) as Record<string, string | undefined>;
  const clientId =
    extra["msalClientId"] ?? process.env["EXPO_PUBLIC_MSAL_CLIENT_ID"] ?? "";
  const authority =
    extra["msalAuthority"] ??
    "https://vorespant.ciamlogin.com/vorespant.onmicrosoft.com";
  if (!clientId) {
    // In dev we still allow mounting the screens; signIn() will throw with a
    // clearer message than the Entra endpoint returning 400 invalid_client.
    addBreadcrumb("auth", "msalClientId missing — signIn will fail");
  }
  return {
    clientId,
    authority,
    scopes: ["openid", "profile", "offline_access", "api://vorespant/.default"],
    redirectUri: "vorespant://auth/callback",
  };
}

/** Discovery document for the CIAM authority. */
export function getDiscovery(authority: string): AuthSession.DiscoveryDocument {
  return {
    authorizationEndpoint: `${authority}/oauth2/v2.0/authorize`,
    tokenEndpoint: `${authority}/oauth2/v2.0/token`,
    revocationEndpoint: `${authority}/oauth2/v2.0/logout`,
  };
}

/**
 * Decode a JWT payload without verifying the signature. Used only to read
 * the `oid` claim — signature verification is the server's job on every
 * API call. Returns `null` for anything that isn't a base64url JSON payload.
 */
function decodeJwtPayload(token: string): Record<string, unknown> | null {
  const parts = token.split(".");
  if (parts.length < 2) return null;
  const payload = parts[1];
  if (!payload) return null;
  try {
    const padded = payload
      .replace(/-/g, "+")
      .replace(/_/g, "/")
      .padEnd(Math.ceil(payload.length / 4) * 4, "=");
    // React Native's atob lives on globalThis when configured; fall back to Buffer.
    const decoded =
      typeof globalThis.atob === "function"
        ? globalThis.atob(padded)
        : // eslint-disable-next-line @typescript-eslint/no-require-imports
          (require("buffer") as { Buffer: { from: (s: string, enc: string) => { toString: (enc: string) => string } } }).Buffer.from(padded, "base64").toString("utf8");
    return JSON.parse(decoded) as Record<string, unknown>;
  } catch {
    return null;
  }
}

/** Pick a stable user ID from whatever Entra gave us (oid → sub → email). */
function userIdFromTokens(tokens: TokenResponse): string {
  const claims =
    decodeJwtPayload(tokens.id_token ?? "") ??
    decodeJwtPayload(tokens.access_token) ??
    {};
  return (
    (claims["oid"] as string | undefined) ??
    (claims["sub"] as string | undefined) ??
    (claims["email"] as string | undefined) ??
    "unknown"
  );
}

/**
 * Kick off the Entra hosted login flow.
 *
 * @param emailHint  Optional `login_hint` forwarded to Entra. Pre-fills the
 *                   email field so the user only has to type their password.
 * @returns          Resolved tokens on success.
 * @throws           `Error("AUTH_CANCELLED")` if the user dismisses the browser.
 * @throws           `Error("AUTH_DENIED")` if Entra returns an access_denied response.
 * @throws           `Error("AUTH_FAILED: <detail>")` for any other failure.
 */
export async function signIn(emailHint?: string): Promise<AuthSessionTokens> {
  const config = getAuthConfig();
  if (!config.clientId) {
    throw new Error(
      "AUTH_FAILED: msalClientId is not configured. Set `extra.msalClientId` in app.json or EXPO_PUBLIC_MSAL_CLIENT_ID in .env.",
    );
  }
  const discovery = getDiscovery(config.authority);

  addBreadcrumb("auth", "signIn.start");

  const request = new AuthSession.AuthRequest({
    clientId: config.clientId,
    scopes: config.scopes,
    redirectUri: config.redirectUri,
    responseType: AuthSession.ResponseType.Code,
    usePKCE: true,
    ...(emailHint
      ? { extraParams: { login_hint: emailHint, prompt: "login" } }
      : {}),
  });

  const result = await request.promptAsync(discovery);

  if (result.type === "cancel" || result.type === "dismiss") {
    addBreadcrumb("auth", "signIn.cancelled");
    throw new Error("AUTH_CANCELLED");
  }
  if (result.type === "error" || result.type !== "success") {
    const description =
      (result.type === "error" && result.error?.description) ||
      (result.type === "error" && result.error?.message) ||
      "unknown";
    addBreadcrumb("auth", "signIn.error", { description });
    if (description.toLowerCase().includes("access_denied")) {
      throw new Error("AUTH_DENIED");
    }
    throw new Error(`AUTH_FAILED: ${description}`);
  }

  const { code } = result.params;
  if (!code) throw new Error("AUTH_FAILED: missing authorization code");
  if (!request.codeVerifier) {
    throw new Error("AUTH_FAILED: missing PKCE verifier — request was not prepared");
  }

  const tokens = await exchangeCodeForTokens({
    code,
    codeVerifier: request.codeVerifier,
    config,
    discovery,
  });

  addBreadcrumb("auth", "signIn.success");
  return tokens;
}

async function exchangeCodeForTokens(args: {
  code: string;
  codeVerifier: string;
  config: AuthConfig;
  discovery: AuthSession.DiscoveryDocument;
}): Promise<AuthSessionTokens> {
  const { code, codeVerifier, config, discovery } = args;
  const body = new URLSearchParams({
    grant_type: "authorization_code",
    client_id: config.clientId,
    code,
    redirect_uri: config.redirectUri,
    code_verifier: codeVerifier,
    scope: config.scopes.join(" "),
  });

  const res = await fetch(discovery.tokenEndpoint!, {
    method: "POST",
    headers: { "content-type": "application/x-www-form-urlencoded" },
    body: body.toString(),
  });

  if (!res.ok) {
    const text = await res.text();
    captureError(new Error(`Token exchange failed: ${res.status}`), {
      status: res.status,
      body: text.slice(0, 500),
    });
    throw new Error(`AUTH_FAILED: token exchange ${res.status}`);
  }

  const json = (await res.json()) as TokenResponse;
  if (!json.refresh_token) {
    throw new Error(
      "AUTH_FAILED: Entra did not return a refresh token — check `offline_access` is in scopes.",
    );
  }
  return {
    accessToken: json.access_token,
    refreshToken: json.refresh_token,
    expiresAt: Date.now() + json.expires_in * 1000,
    userId: userIdFromTokens(json),
  };
}

/**
 * Exchange a refresh token for a new access token. Callers MUST go through
 * `RefreshManager` so parallel 401s don't trigger a refresh stampede.
 *
 * @throws  `Error("REFRESH_INVALID")` if the refresh token has been revoked
 *           (HTTP 400 with `invalid_grant`). Call sites must sign the user out.
 */
export async function refresh(refreshToken: string): Promise<AuthSessionTokens> {
  const config = getAuthConfig();
  const discovery = getDiscovery(config.authority);
  const body = new URLSearchParams({
    grant_type: "refresh_token",
    client_id: config.clientId,
    refresh_token: refreshToken,
    scope: config.scopes.join(" "),
  });

  const res = await fetch(discovery.tokenEndpoint!, {
    method: "POST",
    headers: { "content-type": "application/x-www-form-urlencoded" },
    body: body.toString(),
  });

  if (res.status === 400 || res.status === 401) {
    // Refresh token revoked or expired — caller must sign out.
    addBreadcrumb("auth", "refresh.invalid", { status: res.status });
    throw new Error("REFRESH_INVALID");
  }
  if (!res.ok) {
    const text = await res.text();
    captureError(new Error(`Refresh failed: ${res.status}`), {
      status: res.status,
      body: text.slice(0, 500),
    });
    throw new Error(`AUTH_FAILED: refresh ${res.status}`);
  }

  const json = (await res.json()) as TokenResponse;
  return {
    accessToken: json.access_token,
    // Entra sometimes rotates the refresh token, sometimes doesn't.
    refreshToken: json.refresh_token ?? refreshToken,
    expiresAt: Date.now() + json.expires_in * 1000,
    userId: userIdFromTokens(json),
  };
}

/**
 * Best-effort sign-out. Calls the Entra logout endpoint to revoke the session
 * cookie in the system browser — purely cosmetic on native (no shared cookie
 * jar) but cleans up the hosted session for the next user on shared devices.
 */
export async function signOut(): Promise<void> {
  const config = getAuthConfig();
  try {
    await fetch(`${config.authority}/oauth2/v2.0/logout`, { method: "GET" });
  } catch {
    // Ignore — the local auth-store clear() is what actually signs the user out.
  }
}
