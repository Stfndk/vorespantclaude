import { personaFromIssuer, type Persona } from "./personas";

/**
 * A subset of the access-token claims we rely on in the UI. We intentionally
 * keep this narrow — unpacked claims leak into React state, and anything in
 * React state becomes attack surface.
 *
 * @remarks
 * Source for the shape:
 *   - staff tokens: `infra/identity/workforce-app-registrations.md#token-shape`
 *   - store tokens: `infra/identity/external-id-tenant.md` (custom claims extension)
 */
export interface TokenClaims {
  /** Stable user identifier — Entra object id. */
  oid: string;
  /** Login hint / display username (UPN for staff, email for store users). */
  preferredUsername: string | null;
  /** Full display name. */
  name: string | null;
  /** Issuer — used for tenant detection. */
  iss: string;
  /** Audience. */
  aud: string;
  /** Tenant id. */
  tid: string | null;
  /** Workforce app roles (KS / TSG / Finance / IT) — empty array for store users. */
  roles: readonly string[];
  /** Store-tenant custom claim: store IDs the user has access to (External ID extension). */
  storeIds: readonly string[];
  /** Store-tenant custom claim: primary chain id. */
  chainId: string | null;
  /** Store-tenant custom claim: domain role (Butikspersonale/Butikschef/etc.). */
  storeRole: string | null;
  /** Store-tenant custom claim: locale (`da-DK` / `en-GB`). */
  locale: string | null;
  /** Derived: which tenant the token came from. */
  persona: Persona | null;
  /** Raw token — occasionally useful for debugging. Never log it. */
  raw: string;
}

/**
 * Decode the JWT access token payload into a {@link TokenClaims} view.
 *
 * We do **not** verify the signature here — the token was issued by MSAL
 * within this tab moments ago and the backend revalidates on every request.
 * Treat the decoded claims as advisory (UI routing, display name) and never
 * use them to authorise sensitive operations — that's the API's job.
 *
 * @param token - Raw JWT string (three dot-separated base64url segments).
 * @returns Parsed claims, or `null` if the token is malformed.
 */
export function decodeAccessTokenClaims(token: string): TokenClaims | null {
  const segments = token.split(".");
  if (segments.length !== 3) return null;
  let payload: Record<string, unknown>;
  try {
    payload = JSON.parse(base64UrlDecode(segments[1])) as Record<string, unknown>;
  } catch {
    return null;
  }

  const iss = typeof payload.iss === "string" ? payload.iss : "";
  const persona = personaFromIssuer(iss);

  return {
    oid: typeof payload.oid === "string" ? payload.oid : typeof payload.sub === "string" ? payload.sub : "",
    preferredUsername:
      typeof payload.preferred_username === "string" ? payload.preferred_username : null,
    name: typeof payload.name === "string" ? payload.name : null,
    iss,
    aud: typeof payload.aud === "string" ? payload.aud : "",
    tid: typeof payload.tid === "string" ? payload.tid : null,
    roles: asStringArray(payload.roles),
    storeIds: asStringArray(payload.store_ids),
    chainId: typeof payload.chain_id === "string" ? payload.chain_id : null,
    storeRole: typeof payload.role === "string" ? payload.role : null,
    locale: typeof payload.locale === "string" ? payload.locale : null,
    persona,
    raw: token,
  };
}

/**
 * Returns true when a staff token carries at least one app role. Used by the
 * onboarding guard: a staff user with zero roles has logged in but isn't in
 * any DRS group yet, so we park them on `/onboarding-required` with
 * instructions rather than dumping a cryptic 403.
 */
export function isStaffOnboarded(claims: TokenClaims): boolean {
  if (claims.persona !== "staff") return true; // store users have a different check
  return claims.roles.length > 0;
}

/**
 * Returns true when a store token carries the minimal context the app needs
 * (at least one store id + a store role). Missing custom claims mean the
 * External ID token-customisation extension hasn't fired — usually because
 * the user hasn't completed post-signup profile setup.
 */
export function isStoreOnboarded(claims: TokenClaims): boolean {
  if (claims.persona !== "store") return true;
  return claims.storeIds.length > 0 && claims.storeRole !== null;
}

/** Convenience: onboarded = onboarded-for-persona. */
export function isOnboarded(claims: TokenClaims): boolean {
  return isStaffOnboarded(claims) && isStoreOnboarded(claims);
}

// ---- helpers ---------------------------------------------------------------

function asStringArray(v: unknown): readonly string[] {
  if (!Array.isArray(v)) return [];
  return v.filter((x): x is string => typeof x === "string");
}

/**
 * Browser-safe base64url decoder. We avoid `atob` directly because MSAL tokens
 * use URL-safe encoding (`-` / `_`) and may omit padding.
 */
function base64UrlDecode(input: string): string {
  const normalized = input.replace(/-/g, "+").replace(/_/g, "/");
  const padded = normalized + "==".slice(0, (4 - (normalized.length % 4)) % 4);
  if (typeof atob === "function") {
    // Browser path.
    const binary = atob(padded);
    // Decode as UTF-8 so claims with non-ASCII display names survive.
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
    return new TextDecoder("utf-8").decode(bytes);
  }
  // Node path (tests).
  return Buffer.from(padded, "base64").toString("utf-8");
}
