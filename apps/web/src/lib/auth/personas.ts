/**
 * Persona = which Entra tenant a user belongs to.
 *
 * Two tenants back the portal:
 *   - `store` — Entra External ID tenant (`vorespant.ciamlogin.com`) — store
 *     employees, Købmænd, Distriktchefs, Hovedkontor users.
 *   - `staff` — DRS workforce tenant (`login.microsoftonline.com/dansk-retursystem.dk`)
 *     — DRS Kundeservice, TSG, Finance, IT.
 *
 * The persona decides which MSAL authority + scopes to request. It is picked
 * on the login screen via a chip (see `app/(auth)/login/page.tsx`) and then
 * preserved across the redirect round-trip as an MSAL `state` value.
 *
 * @remarks
 * The alternative ("auto-detect from the email domain") is seductive but
 * brittle: a DRS staffer typing an external email will see the wrong flow and
 * get a silent 401 from the API. An explicit chip is a small UX cost for a
 * massive drop in support tickets.
 */
export type Persona = "store" | "staff";

/** String literal used as the MSAL `state` parameter across the redirect hop. */
const STATE_PREFIX = "vp-persona:";

/**
 * Encodes a persona + optional returnUrl into a single MSAL `state` value.
 *
 * MSAL round-trips `state` across the redirect, so we piggy-back two bits of
 * context on it: which persona chip was picked and where to land afterwards.
 * The value is JSON so the parser stays trivial on the other side.
 */
export function encodePersonaState(persona: Persona, returnUrl?: string | null): string {
  const payload = JSON.stringify({ persona, returnUrl: returnUrl ?? null });
  return `${STATE_PREFIX}${payload}`;
}

/**
 * Inverse of {@link encodePersonaState}. Returns `null` when the incoming state
 * is missing, malformed, or from a different app — never throws.
 */
export function decodePersonaState(
  state: string | null | undefined,
): { persona: Persona; returnUrl: string | null } | null {
  if (!state || !state.startsWith(STATE_PREFIX)) return null;
  const json = state.slice(STATE_PREFIX.length);
  try {
    const parsed = JSON.parse(json) as { persona: unknown; returnUrl: unknown };
    if (parsed.persona !== "store" && parsed.persona !== "staff") return null;
    const returnUrl = typeof parsed.returnUrl === "string" ? parsed.returnUrl : null;
    return { persona: parsed.persona, returnUrl };
  } catch {
    return null;
  }
}

/**
 * Derive the persona from an access-token issuer claim.
 *
 * Used by the claims parser to tag an already-authenticated account with its
 * origin tenant so hooks don't have to thread the persona through every call.
 */
export function personaFromIssuer(iss: string | undefined): Persona | null {
  if (!iss) return null;
  if (iss.includes("ciamlogin.com")) return "store";
  if (iss.includes("login.microsoftonline.com")) return "staff";
  return null;
}
