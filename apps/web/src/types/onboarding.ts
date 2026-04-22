/**
 * Onboarding wizard types — shared across the four-step JRN-006 flow
 * (CVR lookup → profile → staff invites → complete).
 *
 * The backend onboarding endpoint (`POST /api/v1/profile/onboarding`) is
 * 501 Not Implemented until COMP-007 TASK-002 lands the Graph API
 * workforce-invite adapter. Until then, the wizard collects state
 * locally in Zustand + URL and POSTs a stub payload; the 501 response
 * is surfaced as a friendly "under udvikling" message rather than an
 * error banner.
 */

/**
 * CVR lookup response from the DIS adapter. The web client hits the
 * backend's `GET /api/v1/profile/onboarding/cvr/{cvr}` (stubbed) and
 * gets back a normalised shape we render on SCR-050.
 */
export interface CvrLookupResult {
  cvr: string;
  name: string;
  activeSince: string | null;
  address: string;
  industry: string | null;
  employeeCount: number | null;
  /**
   * Navision customer id if the DRS kundekartotek recognises this CVR.
   * `null` when no match — the UI still allows proceeding but flags
   * "ikke registreret som DRS-kunde" and requires a Tomra Service Group
   * follow-up to activate RVM sync.
   */
  navisionCustomerId: string | null;
}

/** Store profile captured on SCR-051. */
export interface StoreProfileDraft {
  /** Pre-filled from CVR lookup; user can override. */
  displayName: string;
  chainId: string;
  /** Retail chain label as rendered in the store switcher. */
  chainLabel: string;
  /** Europe/Copenhagen phone number, digits only. Optional. */
  phone: string;
  contactEmail: string;
  /** Opening hours pattern — free text for now, structured later. */
  openingHours: string;
  /** Which Tomra RVM models the store runs — affects COMP-006 alarm templates. */
  rvmModels: string[];
}

/**
 * One staff invite line. The manager invites N colleagues before
 * completing onboarding; each invite becomes a Graph API guest-user
 * invite once the workforce adapter lands.
 */
export interface StaffInviteDraft {
  /** Client-side id — not persisted; used only for React list keys + removal. */
  id: string;
  name: string;
  email: string;
  role: StaffInviteRole;
}

/** Roles a store manager can assign during onboarding. */
export type StaffInviteRole =
  | "Butikspersonale"
  | "Købmand"
  | "Butikschef";

/**
 * The complete wizard state. Held in Zustand + persisted to
 * sessionStorage so a refresh doesn't lose progress. Each step's page
 * reads the slice it needs and writes back on submit.
 */
export interface OnboardingState {
  /** Step 1 — CVR lookup result, null until the user has looked one up. */
  cvrResult: CvrLookupResult | null;
  /** Step 2 — store profile draft. */
  profile: StoreProfileDraft | null;
  /** Step 3 — staff invite list (may be empty). */
  invites: StaffInviteDraft[];
  /** True once `POST /profile/onboarding` returned 200 (or 501, the stub equivalent). */
  completed: boolean;
  /** ISO timestamp when step 1 was confirmed — used for "opretter butik siden X" copy. */
  startedUtc: string | null;
}
