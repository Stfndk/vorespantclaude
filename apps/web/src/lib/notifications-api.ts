import { z } from "zod";
import type { NotificationInboxPage, NotificationItem } from "@/types/notifications";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";

/**
 * Client-side API wrapper for the notifications surface.
 *
 * This is the browser-side counterpart of `lib/api-client.ts` (which is
 * server-only, Next.js revalidation-aware, and anonymous). These functions
 * are called from React components via the React Query hooks in
 * `hooks/use-notifications.ts`; they read the access token from the MSAL
 * session cookie set by the staff-SSO login flow (COMP-013/014 TASK-002).
 *
 * ## Token handling
 * The token is injected by a thin proxy at `/api/proxy/notifications` that
 * runs inside the Next.js app and forwards the call with the token from
 * the session. We never hold tokens in React state — that keeps the XSS
 * blast radius small.
 *
 * ## Schema validation
 * Every response is validated via Zod. Drift between the .NET DTOs and
 * these TS shapes surfaces as a thrown `ZodError` with a precise path,
 * which React Query surfaces as a render-level error boundary trigger.
 */

const notificationItemSchema = z.object({
  id: z.string().uuid(),
  category: z.string(),
  severity: z.string(),
  title: z.string(),
  body: z.string().nullable(),
  deepLink: z.string().nullable(),
  storeId: z.string().nullable(),
  createdUtc: z.string(),
  readUtc: z.string().nullable(),
});

const inboxPageSchema = z.object({
  items: z.array(notificationItemSchema),
  unreadCount: z.number().int().nonnegative(),
  nextCursor: z.string().nullable(),
});

const unreadCountSchema = z.number().int().nonnegative();

/** Base URL for the proxy route set up in `app/api/proxy/notifications/[...path]/route.ts`. */
const PROXY_BASE = "/api/proxy/notifications";

/** One fetch wrapper for the whole module — uniform error shape, uniform headers. */
async function proxyFetch<T>(
  path: string,
  schema: z.ZodType<T>,
  init?: RequestInit,
): Promise<T> {
  // Ask the MSAL token bridge for a fresh access token. The bridge is
  // registered by `AuthProvider` once MSAL has initialised. When it's not
  // registered yet (e.g. during a test that doesn't mount AuthProvider), we
  // skip the Authorization header — the proxy will then pass through any
  // existing header from the request (useful for tests + local dev).
  let authHeader: Record<string, string> = {};
  try {
    const token = await acquireTokenThroughBridge();
    if (token) authHeader = { authorization: `Bearer ${token}` };
  } catch {
    // `InteractionRequiredAuthError` inside the bridge triggers a redirect
    // navigation, which means this promise will never resolve. Any other
    // error is surfaced as a request-level failure below.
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
    // MSAL session has expired — kick the user back to the login page.
    // The login page preserves `returnUrl` so they land back here after MFA.
    if (typeof window !== "undefined") {
      const here = encodeURIComponent(window.location.pathname + window.location.search);
      window.location.assign(`/login?returnUrl=${here}`);
    }
    throw new Error("session-expired");
  }

  if (!res.ok) {
    // The API returns ProblemDetails on 4xx/5xx — surface the trace id when present
    // so on-call can cross-reference the request in App Insights.
    const problem = (await res.json().catch(() => ({}))) as {
      title?: string;
      status?: number;
      traceId?: string;
    };
    const msg = problem.title ?? `request-failed-${res.status}`;
    const traceSuffix = problem.traceId ? ` (trace=${problem.traceId})` : "";
    throw new Error(`${msg}${traceSuffix}`);
  }

  // 204 No Content — callers that expect void must still satisfy T. We return
  // `undefined` cast through schema; the caller should pass `z.void()`.
  if (res.status === 204) {
    return schema.parse(undefined);
  }

  return schema.parse(await res.json());
}

/**
 * Fetch one page of the caller's inbox.
 *
 * @param opts.cursor     opaque cursor returned by the previous page; `null` on the first call.
 * @param opts.pageSize   how many items to fetch (server clamps at 100).
 * @param opts.onlyUnread if true, the server filters out already-read items.
 */
export async function fetchInboxPage(opts: {
  cursor?: string | null;
  pageSize?: number;
  onlyUnread?: boolean;
}): Promise<NotificationInboxPage> {
  const params = new URLSearchParams();
  if (opts.cursor) params.set("cursor", opts.cursor);
  if (opts.pageSize) params.set("pageSize", String(opts.pageSize));
  if (opts.onlyUnread) params.set("onlyUnread", "true");
  const suffix = params.size === 0 ? "" : `?${params.toString()}`;
  return proxyFetch(`/${suffix}`, inboxPageSchema);
}

/** Fetch the unread-count integer — separate endpoint so the nav badge doesn't download a full page. */
export async function fetchUnreadCount(): Promise<number> {
  return proxyFetch("/unread-count", unreadCountSchema);
}

/** Flip a single notification to read. Server is idempotent — re-marking is a no-op. */
export async function markRead(id: NotificationItem["id"]): Promise<void> {
  await proxyFetch(`/${encodeURIComponent(id)}/read`, z.unknown(), {
    method: "POST",
  });
}

/** Flip every unread item on the caller's inbox to read. Returns the number affected. */
export async function markAllRead(): Promise<number> {
  return proxyFetch("/read-all", unreadCountSchema, { method: "POST" });
}
