import type { TokenClaims } from "./token-claims";

/**
 * Role taxonomy — two parallel sets, one per tenant.
 *
 * The store tenant (External ID) carries a single-valued `role` claim
 * (`storeRole`). The workforce tenant carries a multi-valued `roles` array of
 * app-role identifiers.
 *
 * @see `references/drs-identity.md` for the authoritative directory mapping.
 */

/** App roles assigned to DRS staff via `DRS_VorespPant_*` Entra groups. */
export type StaffAppRole = "KS" | "TSG" | "Finance" | "IT";

/**
 * Store-domain roles carried on the External ID token's `role` claim.
 *
 * Ordered in ascending scope — each role implicitly inherits access from the
 * one before it.
 */
export type StoreRole =
  | "Butiksmedarbejder"
  | "Butikschef"
  | "Købmand"
  | "Distriktchef"
  | "Hovedkontor";

/** All valid staff app-role values. */
export const STAFF_APP_ROLES: readonly StaffAppRole[] = ["KS", "TSG", "Finance", "IT"];

/** All valid store-domain role values in scope order. */
export const STORE_ROLES: readonly StoreRole[] = [
  "Butiksmedarbejder",
  "Butikschef",
  "Købmand",
  "Distriktchef",
  "Hovedkontor",
];

/**
 * Returns true when the given claims belong to a signed-in DRS staff user.
 *
 * Staff users live on the workforce tenant; store users (even Hovedkontor)
 * live on External ID.
 */
export function isStaff(claims: TokenClaims | null): boolean {
  return claims?.persona === "staff";
}

/**
 * Returns true when the given claims belong to a signed-in store-persona user
 * (including Hovedkontor HQ users who federate via External ID).
 */
export function isStorePersona(claims: TokenClaims | null): boolean {
  return claims?.persona === "store";
}

/**
 * Returns true if the account carries at least one of the named app roles.
 * Empty `required` accepts any signed-in staff account.
 */
export function hasAnyAppRole(
  claims: TokenClaims | null,
  required: readonly StaffAppRole[],
): boolean {
  if (!isStaff(claims)) return false;
  if (required.length === 0) return true;
  return (claims!.roles ?? []).some((r) => (required as readonly string[]).includes(r));
}

/**
 * Returns true if the store-domain role is the given value or higher in scope
 * (e.g. `Distriktchef` accepts `Distriktchef` and `Hovedkontor`).
 */
export function storeRoleAtLeast(claims: TokenClaims | null, minimum: StoreRole): boolean {
  if (!isStorePersona(claims)) return false;
  const current = claims!.storeRole as StoreRole | null;
  if (!current) return false;
  const currentIdx = STORE_ROLES.indexOf(current);
  const minIdx = STORE_ROLES.indexOf(minimum);
  if (currentIdx < 0 || minIdx < 0) return false;
  return currentIdx >= minIdx;
}

// ---- section-level predicates ---------------------------------------------

/**
 * `/store/**` — any signed-in store-persona user can access, regardless of
 * store-domain role. Section gating happens per-page (e.g. Personale is
 * Butikschef+).
 */
export function canAccessStore(claims: TokenClaims | null): boolean {
  return isStorePersona(claims);
}

/**
 * `/regional/**` — Distriktchef and above on the store tenant. Hovedkontor
 * users inherit access because they oversee all regions.
 */
export function canAccessRegional(claims: TokenClaims | null): boolean {
  return storeRoleAtLeast(claims, "Distriktchef");
}

/**
 * `/hq/**` — either a Hovedkontor store-persona user, or any DRS staff member
 * with an operational app role (KS/TSG/Finance/IT). Hovedkontor represents a
 * chain-level customer-side HQ; staff see the same surface from the service
 * side.
 */
export function canAccessHq(claims: TokenClaims | null): boolean {
  if (storeRoleAtLeast(claims, "Hovedkontor")) return true;
  return hasAnyAppRole(claims, STAFF_APP_ROLES);
}

/**
 * `/drs/**` — DRS-internal admin tools. TSG (Technical Support Group) and IT
 * are the operators; KS and Finance see read-only panels mounted under /hq.
 */
export function canAccessDrs(claims: TokenClaims | null): boolean {
  return hasAnyAppRole(claims, ["TSG", "IT"]);
}
