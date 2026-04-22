/**
 * Deep-link routing for push payloads + `vorespant://` scheme URLs
 * (COMP-001 TASK-006).
 *
 * The worker attaches a `deepLink` field to every push payload (see
 * `services/notifications-worker/src/FCMChannelSender.cs`), for example:
 *
 *   ```json
 *   {
 *     "title":    "Ny alarm — Føtex Nørrebro",
 *     "body":     "RVM 3 rapporterer E401 (papirstop)",
 *     "data": {
 *       "deepLink":        "vorespant://alarms/alarm_8f3a",
 *       "notificationId":  "notif_abc",
 *       "severity":        "warning"
 *     }
 *   }
 *   ```
 *
 * When the user taps the push (from any state — foreground, background, or
 * cold start from killed) we translate the deep-link into an Expo-Router
 * path and navigate. Arbitrary path shapes are allowed, but we normalise
 * the known ones so pushes from the worker line up with the routes the
 * mobile app actually ships.
 */

import { router } from "expo-router";
import * as Linking from "expo-linking";
import { addBreadcrumb } from "@/lib/telemetry";

/** URL scheme registered in `app.json`. */
export const VORESPANT_SCHEME = "vorespant";

/**
 * Parse a `vorespant://…` URL (or a bare path like `/alarms/123`) into the
 * route string that Expo Router expects.
 *
 * Returns `null` when the URL is malformed, references a foreign scheme, or
 * points outside the allow-list of known sections. Callers should treat a
 * `null` return as "no navigation" — **never** blindly push an arbitrary
 * parsed string. This is the central defence against phishing pushes from
 * a compromised FCM topic.
 */
export function resolveDeepLink(raw: string | null | undefined): string | null {
  if (!raw) return null;
  const trimmed = raw.trim();
  if (trimmed.length === 0) return null;

  // Strip the scheme prefix if present — Linking.parse handles this for us,
  // but we also accept bare paths like `/alarms/abc` that the worker may send.
  let path: string;
  if (trimmed.startsWith(`${VORESPANT_SCHEME}://`)) {
    const parsed = Linking.parse(trimmed);
    if (parsed.scheme !== VORESPANT_SCHEME) return null;
    const segments = parsed.path ? `/${parsed.path.replace(/^\/+/, "")}` : "/";
    const qs = Object.entries(parsed.queryParams ?? {})
      .filter(([, v]) => v !== undefined && v !== null)
      .map(([k, v]) =>
        Array.isArray(v)
          ? v.map((item) => `${encodeURIComponent(k)}=${encodeURIComponent(String(item))}`).join("&")
          : `${encodeURIComponent(k)}=${encodeURIComponent(String(v))}`,
      )
      .join("&");
    path = qs.length > 0 ? `${segments}?${qs}` : segments;
  } else if (trimmed.startsWith("/")) {
    path = trimmed;
  } else if (trimmed.startsWith("https://") || trimmed.startsWith("http://")) {
    // External URL — out of scope for in-app navigation. Caller can decide
    // whether to open in the system browser; we refuse to route it.
    return null;
  } else {
    path = `/${trimmed}`;
  }

  if (!isAllowedPath(path)) return null;
  return path;
}

/**
 * Allow-list of path prefixes the deep-link handler will navigate to.
 * Every known push category must land on one of these.
 */
const ALLOWED_PREFIXES: readonly string[] = [
  "/alarms",
  "/pickups",
  "/approvals",
  "/notifications",
  "/kpi",
  "/(tabs)",
];

function isAllowedPath(path: string): boolean {
  const clean = path.split("?")[0] ?? path;
  return ALLOWED_PREFIXES.some((prefix) =>
    clean === prefix || clean.startsWith(`${prefix}/`) || clean.startsWith(`${prefix}?`),
  );
}

/**
 * Navigate to a deep-link. Safe to call from any context — if the URL is
 * not allowed the call is a silent no-op and a breadcrumb is dropped so we
 * can see rejections in Sentry.
 *
 * The cast to `never` is required because Expo Router's typed routes
 * generic can't accept an arbitrary string; we've already constrained the
 * input through {@link resolveDeepLink} so we're not smuggling in anything
 * unsafe.
 */
export function navigateToDeepLink(raw: string | null | undefined): boolean {
  const path = resolveDeepLink(raw);
  if (!path) {
    addBreadcrumb("deep-link", "rejected", { raw });
    return false;
  }
  addBreadcrumb("deep-link", "navigate", { path });
  router.push(path as never);
  return true;
}

/**
 * Extract the deep-link string from a push-notification data payload.
 * The field is always `data.deepLink` but we accept `data.url` and
 * `data.link` as fallbacks so third-party test senders work without extra
 * config.
 */
export function extractDeepLink(
  data: Record<string, unknown> | undefined,
): string | null {
  if (!data) return null;
  const candidates = [data["deepLink"], data["url"], data["link"]];
  for (const c of candidates) {
    if (typeof c === "string" && c.length > 0) return c;
  }
  return null;
}
