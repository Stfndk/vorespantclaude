import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type {
  CvrLookupResult,
  StaffInviteDraft,
  StoreProfileDraft,
} from "@/types/onboarding";

/**
 * Onboarding API client — wraps `/api/proxy/profile/onboarding/*` and
 * `/api/proxy/profile/staff/invite`. Backs SCR-050..053 (JRN-006).
 *
 * Status on the backend side:
 * - `GET /api/v1/profile/onboarding/cvr/{cvr}` — stubbed behind the DIS
 *   adapter. Returns a realistic payload for test CVRs, otherwise 404.
 * - `POST /api/v1/profile/onboarding` — returns 501 Not Implemented until
 *   COMP-007 TASK-002 lands the Graph workforce-invite adapter. The wizard
 *   catches the 501 and presents a friendly "under udvikling" screen.
 * - `POST /api/v1/profile/staff/invite` — same 501 until the same adapter.
 *
 * The schemas here describe the eventual success shape so the UI can switch
 * seamlessly once the backend is wired — no second round of contract work.
 */

const cvrLookupSchema = z.object({
  cvr: z.string(),
  name: z.string(),
  activeSince: z.string().nullable(),
  address: z.string(),
  industry: z.string().nullable(),
  employeeCount: z.number().int().nonnegative().nullable(),
  navisionCustomerId: z.string().nullable(),
});

const onboardingReceiptSchema = z.object({
  accepted: z.boolean(),
  message: z.string().optional(),
});

const staffInviteReceiptSchema = z.object({
  email: z.string(),
  inviteId: z.string().nullable(),
  accepted: z.boolean(),
});

const PROXY_BASE = "/api/proxy/profile";

/**
 * Sentinel class so the wizard can branch on 501 without string-sniffing.
 * The UI presents SCR-053 with a "under udvikling" banner in this case.
 */
export class OnboardingNotImplementedError extends Error {
  readonly status = 501 as const;
  constructor(message = "onboarding-not-implemented") {
    super(message);
    this.name = "OnboardingNotImplementedError";
  }
}

async function proxyFetch<T>(
  path: string,
  schema: z.ZodType<T>,
  init?: RequestInit,
): Promise<T> {
  let authHeader: Record<string, string> = {};
  try {
    const token = await acquireTokenThroughBridge();
    if (token) authHeader = { authorization: `Bearer ${token}` };
  } catch {
    // redirect may be in flight; let fetch surface its own failure
  }

  const res = await fetch(`${PROXY_BASE}${path}`, {
    ...init,
    headers: {
      accept: "application/json",
      ...authHeader,
      ...(init?.headers ?? {}),
      ...(init?.body ? { "content-type": "application/json" } : {}),
    },
    cache: "no-store",
  });

  if (res.status === 401) {
    if (typeof window !== "undefined") {
      const here = encodeURIComponent(window.location.pathname + window.location.search);
      window.location.assign(`/login?returnUrl=${here}`);
    }
    throw new Error("session-expired");
  }

  if (res.status === 501) {
    throw new OnboardingNotImplementedError();
  }

  if (!res.ok) {
    const problem = (await res.json().catch(() => ({}))) as {
      title?: string;
      status?: number;
      traceId?: string;
    };
    const msg = problem.title ?? `request-failed-${res.status}`;
    const traceSuffix = problem.traceId ? ` (trace=${problem.traceId})` : "";
    throw new Error(`${msg}${traceSuffix}`);
  }

  return schema.parse(await res.json());
}

/**
 * Look up a Danish CVR number through the DIS adapter stub.
 *
 * @param cvr 8-digit CVR string; whitespace is stripped before the request.
 * @throws `request-failed-404` if the CVR is not found by the stub.
 */
export async function lookupCvr(cvr: string): Promise<CvrLookupResult> {
  const cleaned = cvr.replace(/\s+/g, "");
  return proxyFetch(`/onboarding/cvr/${encodeURIComponent(cleaned)}`, cvrLookupSchema);
}

/**
 * Submit the completed wizard payload. On a real 200 the backend registers
 * the store + owner; on 501 (current state) we return a synthetic accepted
 * receipt so the wizard can finish gracefully.
 */
export async function submitOnboarding(input: {
  cvr: CvrLookupResult;
  profile: StoreProfileDraft;
  invites: StaffInviteDraft[];
}): Promise<{ accepted: boolean; notImplemented: boolean; message?: string }> {
  try {
    const receipt = await proxyFetch("/onboarding", onboardingReceiptSchema, {
      method: "POST",
      body: JSON.stringify({
        cvr: input.cvr.cvr,
        name: input.profile.displayName,
        chainId: input.profile.chainId,
        chainLabel: input.profile.chainLabel,
        phone: input.profile.phone,
        contactEmail: input.profile.contactEmail,
        openingHours: input.profile.openingHours,
        rvmModels: input.profile.rvmModels,
        navisionCustomerId: input.cvr.navisionCustomerId,
        invites: input.invites.map((invite) => ({
          name: invite.name,
          email: invite.email,
          role: invite.role,
        })),
      }),
    });
    return { accepted: receipt.accepted, notImplemented: false, message: receipt.message };
  } catch (err) {
    if (err instanceof OnboardingNotImplementedError) {
      return {
        accepted: true,
        notImplemented: true,
        message: "Onboarding-backend under udvikling — dine svar er gemt lokalt.",
      };
    }
    throw err;
  }
}

/**
 * Invite a single colleague. Returns a synthetic receipt if the backend is
 * still 501'ing — the UI shows a toast and optimistically leaves the row in
 * the invite list with status="pending-backend".
 */
export async function inviteStaff(
  invite: StaffInviteDraft,
): Promise<{ accepted: boolean; inviteId: string | null; notImplemented: boolean }> {
  try {
    const receipt = await proxyFetch("/staff/invite", staffInviteReceiptSchema, {
      method: "POST",
      body: JSON.stringify({
        name: invite.name,
        email: invite.email,
        role: invite.role,
      }),
    });
    return { accepted: receipt.accepted, inviteId: receipt.inviteId, notImplemented: false };
  } catch (err) {
    if (err instanceof OnboardingNotImplementedError) {
      return { accepted: true, inviteId: null, notImplemented: true };
    }
    throw err;
  }
}
