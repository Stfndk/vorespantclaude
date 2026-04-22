import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type { ApprovalItem, ApprovalListPage } from "@/types/approvals";

/**
 * Approvals API client — browser-side wrapper around `/api/proxy/approvals/*`.
 *
 * Mirrors the convention shared by `kpi-api.ts`, `reports-api.ts`, and
 * `visits-api.ts`:
 *   - Zod-validates every response so backend/frontend drift fails at the
 *     edge, not deep inside a component.
 *   - Stamps the MSAL access token via the token bridge.
 *   - 401 redirects to `/login?returnUrl=<current>`.
 *
 * Backs SCR-060 (approvals inbox) + SCR-061 (approval detail + decision).
 * Hooks in `src/hooks/use-approvals.ts` are the only callers — that keeps
 * query keys and invalidation rules consistent.
 */

const approvalItemSchema = z.object({
  id: z.string().uuid(),
  storeId: z.string(),
  subject: z.string(),
  reason: z.string(),
  detail: z.string().nullable(),
  status: z.string(),
  raisedByUserId: z.string(),
  decidedByUserId: z.string().nullable(),
  decisionNote: z.string().nullable(),
  createdUtc: z.string(),
  decidedUtc: z.string().nullable(),
});

const approvalSummarySchema = z.object({
  pendingCount: z.number().int().nonnegative(),
  oldestPendingUtc: z.string().nullable(),
});

const approvalListSchema = z.object({
  items: z.array(approvalItemSchema),
  summary: approvalSummarySchema,
});

const PROXY_BASE = "/api/proxy/approvals";

/** Shared proxy fetch wrapper — same shape as the other *-api modules. */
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
    // token bridge may have triggered a redirect; let the fetch below
    // surface its own failure if the redirect doesn't complete.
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

  return schema.parse(await res.json());
}

/**
 * Fetch the caller's pending approval list + summary.
 *
 * @param limit how many items to fetch (server clamps to 100). Defaults
 *              to 50 to match the backend default.
 */
export async function fetchPendingApprovals(limit = 50): Promise<ApprovalListPage> {
  const params = new URLSearchParams({ limit: String(limit) });
  return proxyFetch(`/pending?${params.toString()}`, approvalListSchema);
}

/** Approve a single approval with an optional note. */
export async function approveApproval(
  id: string,
  note?: string,
): Promise<ApprovalItem> {
  return proxyFetch(`/${encodeURIComponent(id)}/approve`, approvalItemSchema, {
    method: "POST",
    body: JSON.stringify({ note: note ?? null }),
  });
}

/** Reject a single approval — note is strongly recommended but not required. */
export async function rejectApproval(
  id: string,
  note?: string,
): Promise<ApprovalItem> {
  return proxyFetch(`/${encodeURIComponent(id)}/reject`, approvalItemSchema, {
    method: "POST",
    body: JSON.stringify({ note: note ?? null }),
  });
}

/** Withdraw a pending approval — scoped to the original raiser server-side. */
export async function withdrawApproval(
  id: string,
  note?: string,
): Promise<ApprovalItem> {
  return proxyFetch(`/${encodeURIComponent(id)}/withdraw`, approvalItemSchema, {
    method: "POST",
    body: JSON.stringify({ note: note ?? null }),
  });
}
