import type { Configuration, LogLevel as MsalLogLevel } from "@azure/msal-browser";
import type { Persona } from "./personas";

/**
 * Build the MSAL PublicClientApplication configuration for a given persona.
 *
 * We keep this as a factory rather than a module-level constant so the config
 * reads env vars at call time — that lets tests override them with
 * `vi.stubEnv` and lets Next.js pick up the right value in Server Components
 * vs Client Components (though MSAL only ever runs in the browser).
 *
 * Required env vars:
 *   - `NEXT_PUBLIC_ENTRA_STORE_CLIENT_ID`   — `vorespant-web` SPA app registration
 *   - `NEXT_PUBLIC_ENTRA_STORE_AUTHORITY`   — full External ID authority URL
 *   - `NEXT_PUBLIC_ENTRA_STAFF_CLIENT_ID`   — `vorespant-web-staff` SPA app registration
 *   - `NEXT_PUBLIC_ENTRA_STAFF_AUTHORITY`   — workforce tenant v2 authority URL
 *   - `NEXT_PUBLIC_ENTRA_REDIRECT_URI`      — e.g. `http://localhost:3000/auth-redirect`
 *   - `NEXT_PUBLIC_ENTRA_POST_LOGOUT_URI`   — e.g. `http://localhost:3000/`
 *
 * @remarks
 * Store and staff use different authority URLs and client IDs, so we build a
 * separate PublicClientApplication per persona. One shared instance with two
 * authorities is possible but interleaves cache entries in confusing ways —
 * explicit instances are easier to reason about and to test.
 *
 * `cacheLocation: "sessionStorage"` is a deliberate choice: an MSAL refresh
 * token in `localStorage` survives tab close + browser restart, which is a
 * long-lived XSS hazard for a portal with financial data. `sessionStorage`
 * limits the token to the tab that obtained it — users re-auth on browser
 * restart but Conditional Access's 30-day sign-in-frequency policy means
 * most re-auths are silent anyway.
 */
export interface MsalConfigEnv {
  storeClientId: string;
  storeAuthority: string;
  staffClientId: string;
  staffAuthority: string;
  redirectUri: string;
  postLogoutUri: string;
}

export function readMsalConfigEnv(source: Record<string, string | undefined> = process.env as Record<string, string | undefined>): MsalConfigEnv {
  const required = (key: string) => {
    const v = source[key];
    if (!v) {
      throw new Error(`[msal-config] Missing required env var ${key}`);
    }
    return v;
  };
  return {
    storeClientId: required("NEXT_PUBLIC_ENTRA_STORE_CLIENT_ID"),
    storeAuthority: required("NEXT_PUBLIC_ENTRA_STORE_AUTHORITY"),
    staffClientId: required("NEXT_PUBLIC_ENTRA_STAFF_CLIENT_ID"),
    staffAuthority: required("NEXT_PUBLIC_ENTRA_STAFF_AUTHORITY"),
    redirectUri: required("NEXT_PUBLIC_ENTRA_REDIRECT_URI"),
    postLogoutUri: required("NEXT_PUBLIC_ENTRA_POST_LOGOUT_URI"),
  };
}

/**
 * Build a {@link Configuration} for one persona. The caller passes it to
 * `new PublicClientApplication(config)` and calls `await msal.initialize()`.
 *
 * @param persona - Which tenant this config targets.
 * @param env     - Env vars, typically the result of {@link readMsalConfigEnv}.
 * @param logger  - Optional logger shim. Defaults to a no-op — MSAL is very
 *                  chatty at Verbose and we only want its output wired into
 *                  App Insights in production.
 */
export function buildMsalConfig(
  persona: Persona,
  env: MsalConfigEnv,
  logger?: (level: MsalLogLevel, message: string, containsPii: boolean) => void,
): Configuration {
  const clientId = persona === "staff" ? env.staffClientId : env.storeClientId;
  const authority = persona === "staff" ? env.staffAuthority : env.storeAuthority;
  const knownAuthorityHost = new URL(authority).host;

  return {
    auth: {
      clientId,
      authority,
      // `knownAuthorities` is required for External ID (ciamlogin.com). The
      // workforce authority is on login.microsoftonline.com, which MSAL trusts
      // implicitly, so listing it costs nothing.
      knownAuthorities: [knownAuthorityHost],
      redirectUri: env.redirectUri,
      postLogoutRedirectUri: env.postLogoutUri,
      // Match the app registration: auth-code + PKCE only. No implicit flow.
      navigateToLoginRequestUrl: false,
    },
    cache: {
      cacheLocation: "sessionStorage",
      // We need the MSAL cache to survive page refreshes while the tab is
      // open, which `sessionStorage` does. Off across restarts — on purpose.
      storeAuthStateInCookie: false,
      // Claims-based rotation is cheap — err on the side of fresh.
      temporaryCacheLocation: "sessionStorage",
    },
    system: {
      loggerOptions: logger
        ? { loggerCallback: logger, logLevel: 2 /* Info */, piiLoggingEnabled: false }
        : undefined,
      // Prevents MSAL from trying to use the native broker on Windows —
      // portal users run in browser tabs, not desktop shells.
      allowNativeBroker: false,
    },
  };
}
