import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type {
  CancelVisitBody,
  CreateVisitBody,
  RescheduleVisitBody,
  Visit,
  VisitSlot,
} from "@/types/visits";

/**
 * Visits API client — browser-side wrapper around `/api/proxy/visits/*`.
 *
 * Mirrors the pattern established by `notifications-api.ts`:
 *   - Zod-validates every response so C#-vs-TS drift surfaces at the edge.
 *   - Acquires the MSAL access token through the bridge and stamps
 *     `Authorization: Bearer <token>` before forwarding via the proxy.
 *   - On 401 Unauthorized, redirects the browser to `/login?returnUrl=...`
 *     (session-expired recovery).
 *
 * Hooks in `src/hooks/use-visits.ts` consume these functions; components
 * should always go through the hooks, never call these directly — that keeps
 * cache invalidation consistent.
 */

const visitSchema = z.object({
  id: z.string().uuid(),
  storeId: z.string().uuid(),
  scheduledFor: z.string(),
  status: z.string(),
  requestedByUserId: z.string().uuid(),
  notes: z.string().nullable(),
  autoApprovedAt: z.string().nullable(),
});

const visitListSchema = z.array(visitSchema);

const visitSlotSchema = z.object({
  startUtc: z.string(),
  endUtc: z.string(),
  available: z.boolean(),
  unavailableReason: z.string().nullable(),
  eligibleForAutoApprove: z.boolean(),
  capacityRemaining: z.number().int().nonnegative(),
  capacityTotal: z.number().int().positive(),
});

const visitSlotListSchema = z.array(visitSlotSchema);

const PROXY_BASE = "/api/proxy/visits";

/**
 * Shared fetch wrapper for this module. Applies uniform auth, accept + content
 * headers, 401 → login redirect, and Zod parsing of the success body.
 */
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
    // Interaction-required inside the bridge triggers a redirect; we won't
    // reach here. Any other bridge error surfaces below as a request error.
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

  if (res.status === 204) return schema.parse(undefined);
  return schema.parse(await res.json());
}

/**
 * List upcoming visits for a store within the supplied window.
 *
 * @param storeId    owning store id.
 * @param windowDays how far forward to look (backend default: 30).
 */
export async function listUpcomingVisits(opts: {
  storeId: string;
  windowDays?: number;
}): Promise<Visit[]> {
  const params = new URLSearchParams({ storeId: opts.storeId });
  if (opts.windowDays) params.set("windowDays", String(opts.windowDays));
  return proxyFetch<Visit[]>(`/?${params.toString()}`, visitListSchema);
}

/**
 * Get one visit by id, or null when the API returns 404.
 * Callers that want a "hard-fail on missing" shape can map `null → throw`.
 */
export async function getVisit(id: string): Promise<Visit | null> {
  try {
    return await proxyFetch<Visit>(`/${encodeURIComponent(id)}`, visitSchema);
  } catch (err) {
    if (err instanceof Error && err.message.startsWith("Not Found")) return null;
    throw err;
  }
}

/**
 * Fetch the month-scoped visit calendar for a store. The backend returns
 * every visit whose `scheduledFor` falls inside the supplied year+month.
 */
export async function getVisitCalendar(opts: {
  storeId: string;
  year: number;
  month: number;
}): Promise<Visit[]> {
  const params = new URLSearchParams({
    storeId: opts.storeId,
    year: String(opts.year),
    month: String(opts.month),
  });
  return proxyFetch<Visit[]>(`/calendar?${params.toString()}`, visitListSchema);
}

/**
 * Create a new visit request. GAP-002 auto-approve fires server-side when
 * the slot is > 48h in the future *and* capacity is not saturated — the
 * returned DTO carries `autoApprovedAt` populated on the green path.
 */
export async function createVisit(body: CreateVisitBody): Promise<Visit> {
  return proxyFetch<Visit>("/", visitSchema, {
    method: "POST",
    body: JSON.stringify(body),
  });
}

/** Reschedule an existing visit to a new slot. Throws 409 if the new slot is invalid. */
export async function rescheduleVisit(id: string, body: RescheduleVisitBody): Promise<Visit> {
  return proxyFetch<Visit>(`/${encodeURIComponent(id)}/reschedule`, visitSchema, {
    method: "PATCH",
    body: JSON.stringify(body),
  });
}

/** Cancel an existing visit. `reason` is free-text and optional. */
export async function cancelVisit(id: string, body?: CancelVisitBody): Promise<Visit> {
  return proxyFetch<Visit>(`/${encodeURIComponent(id)}/cancel`, visitSchema, {
    method: "POST",
    body: JSON.stringify(body ?? {}),
  });
}

/**
 * Fetch the bookable slots for a given date + store. The backend returns an
 * array of `VisitSlot` objects including the GAP-002 eligibility flag and the
 * remaining capacity. The slot picker UI renders the list directly.
 *
 * Endpoint: `GET /api/v1/visits/slots?storeId=...&date=YYYY-MM-DD`
 */
export async function listVisitSlots(opts: {
  storeId: string;
  date: string; // YYYY-MM-DD
}): Promise<VisitSlot[]> {
  const params = new URLSearchParams({ storeId: opts.storeId, date: opts.date });
  return proxyFetch<VisitSlot[]>(`/slots?${params.toString()}`, visitSlotListSchema);
}
