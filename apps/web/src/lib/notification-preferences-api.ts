import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type { NotificationPreference } from "@/types/notifications";

/**
 * Notification preferences API client — browser-side wrapper around
 * `/api/proxy/notifications/preferences`.
 *
 * Backs SCR-101 (preferences matrix) and the GAP-007 per-category × per-channel
 * × per-severity configuration. The shape mirrors
 * `Vorespant.Application/Profile/Dtos/NotificationPreferenceDto.cs`; every
 * response is Zod-validated so drift fails loudly at the edge.
 *
 * Kept in its own module instead of extending `notifications-api.ts` — the
 * inbox surface and the preferences surface have different caching rules, and
 * keeping them apart lets the two React Query hook sets evolve independently.
 */

const preferenceSchema = z
  .object({
    category: z.string(),
    enabled: z.boolean(),
    channels: z.array(z.string()),
    minimumSeverity: z.string(),
    quietHoursStart: z.string().nullable(),
    quietHoursEnd: z.string().nullable(),
  })
  // Sanity-check the quiet-hours invariant server-side — end must be set iff
  // start is. The backend validator enforces this too but re-asserting here
  // means a broken backend can't silently half-populate the UI.
  .refine(
    (p) => (p.quietHoursStart === null) === (p.quietHoursEnd === null),
    { message: "quietHoursStart and quietHoursEnd must be both set or both null" },
  );

const preferenceListSchema = z.array(preferenceSchema);

const PROXY_BASE = "/api/proxy/notifications";

/** Shared proxy fetch wrapper — token, 401 redirect, ProblemDetails surfacing. */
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
    // Token bridge may be mid-redirect; let fetch surface its own error.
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

/** Fetch the caller's full preferences matrix — one row per GAP-007 category. */
export async function fetchNotificationPreferences(): Promise<NotificationPreference[]> {
  return proxyFetch("/preferences", preferenceListSchema);
}

/**
 * Replace the caller's preferences. The server accepts a partial array —
 * categories omitted are left alone. The returned list is the full post-update
 * state.
 *
 * Client-side validation: every entry with a non-null `quietHoursStart` must
 * also carry a non-null `quietHoursEnd`, and both must match `HH:mm`. Throws
 * before hitting the wire so the user sees the error at the form layer.
 */
export async function updateNotificationPreferences(
  prefs: NotificationPreference[],
): Promise<NotificationPreference[]> {
  for (const pref of prefs) {
    const startSet = pref.quietHoursStart !== null;
    const endSet = pref.quietHoursEnd !== null;
    if (startSet !== endSet) {
      throw new Error(
        `quiet-hours-mismatch:${pref.category}`,
      );
    }
    if (startSet && !isHhMm(pref.quietHoursStart!)) {
      throw new Error(`quiet-hours-start-invalid:${pref.category}`);
    }
    if (endSet && !isHhMm(pref.quietHoursEnd!)) {
      throw new Error(`quiet-hours-end-invalid:${pref.category}`);
    }
  }

  return proxyFetch("/preferences", preferenceListSchema, {
    method: "PUT",
    body: JSON.stringify({ preferences: prefs }),
  });
}

/** Strict HH:mm matcher (00:00 – 23:59). */
function isHhMm(value: string): boolean {
  return /^([01]\d|2[0-3]):[0-5]\d$/.test(value);
}
