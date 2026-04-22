import type { Persona } from "./personas";

/**
 * Scope sets we request from each tenant. Kept in one place so nobody adds a
 * scope request deep inside a component and skips the security review.
 *
 * The `openid`, `profile`, `offline_access` scopes are auto-added by MSAL —
 * we don't list them here. Only API-audience scopes go in the arrays below.
 *
 * @remarks
 * DRS IT has standing policy: scopes are audit-logged on first consent. If a
 * new scope appears here, a change ticket is required before the next
 * production deploy. See `infra/identity/workforce-app-registrations.md`.
 */

/** Scopes for the store-facing API (External ID → `api://vorespant`). */
export const STORE_API_SCOPES = [
  "api://vorespant/VorespApi.Read",
  "api://vorespant/VorespApi.Write",
] as const;

/** Scopes for the staff API (workforce tenant → `api://vorespant-staff`). */
export const STAFF_API_SCOPES = [
  "api://vorespant-staff/VorespStaff.KS",
  "api://vorespant-staff/VorespStaff.TSG",
] as const;

/**
 * Default scope set to request during initial login per persona. For runtime
 * token acquisition you can pass a narrower set to `acquireAccessToken`.
 */
export function defaultLoginScopes(persona: Persona): readonly string[] {
  return persona === "staff" ? STAFF_API_SCOPES : STORE_API_SCOPES;
}

/**
 * Scopes to request when refreshing silently for an API call. Separate from
 * login scopes so we can narrow the requested token audience without re-
 * prompting the user — MSAL caches by scope tuple.
 */
export function apiScopes(persona: Persona): readonly string[] {
  return persona === "staff" ? STAFF_API_SCOPES : STORE_API_SCOPES;
}
