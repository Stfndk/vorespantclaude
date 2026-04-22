import { z } from "zod";
import type {
  KioskAlert,
  KioskDashboard,
  KioskDeviceToken,
  KioskMessage,
  KioskNextPickup,
  KioskRvm,
  KioskRvmStatus,
  KioskSummary,
} from "@/types/kiosk";

/**
 * Kiosk API client — browser-side wrapper around `/api/proxy/kiosk/*`.
 *
 * The kiosk surface does not use MSAL (SCR-110 is wall-mounted and has no
 * signed-in user). Instead, the device bootstraps a long-lived rotated
 * token via `/api/v1/kiosk/auth/device` and every subsequent request
 * stamps `Authorization: KioskDevice <token>`. See `kiosk-auth.ts` for
 * the token lifecycle.
 *
 * Every response goes through Zod validation at the browser edge for the
 * same reason the approvals / KPI / reports APIs do — drift between the
 * C# DTO and the TypeScript shape should fail loudly rather than render
 * undefined in a tile.
 *
 * @remarks
 * The fetcher deliberately does not redirect on 401. A kiosk that falls
 * out of auth is better off showing the SCR-111 offline state (last known
 * dashboard + orange banner) than bouncing through a login page no one is
 * there to complete — the device will rotate its token on the next
 * scheduled refresh, or a technician will rekey it.
 */

const PROXY_BASE = "/api/proxy/kiosk";

// ---- Zod schemas (mirror src/types/kiosk.ts) -------------------------------

const rvmStatusSchema: z.ZodType<KioskRvmStatus> = z.enum([
  "ok",
  "warning",
  "critical",
  "offline",
]);

const rvmSchema: z.ZodType<KioskRvm> = z.object({
  id: z.string(),
  status: rvmStatusSchema,
  statusLabel: z.string(),
  unitsToday: z.number().int().nonnegative(),
  fillPercent: z.number().min(0).max(100),
  binLabel: z.string(),
  note: z.string().nullable(),
  uptimePercent: z.number().min(0).max(100).nullable(),
});

const summarySchema: z.ZodType<KioskSummary> = z.object({
  unitsToday: z.number().int().nonnegative(),
  depositDkk: z.number(),
  openCases: z.number().int().nonnegative(),
  uptimeDayPercent: z.number().min(0).max(100),
});

const nextPickupSchema: z.ZodType<KioskNextPickup> = z.object({
  scheduledUtc: z.string(),
  driverName: z.string().nullable(),
  driverInitials: z.string().nullable(),
  etaText: z.string().nullable(),
  estimatedUnits: z.number().int().nonnegative().nullable(),
  boxCount: z.number().int().nonnegative().nullable(),
});

const alertSchema: z.ZodType<KioskAlert> = z.object({
  id: z.string(),
  severity: z.enum(["P1", "P2", "P3"]),
  rvmId: z.string().nullable(),
  title: z.string(),
  detail: z.string().nullable(),
  slaMinutesRemaining: z.number().int().nullable(),
  openedUtc: z.string(),
});

const messageSchema: z.ZodType<KioskMessage> = z.object({
  id: z.string(),
  kind: z.enum(["info", "ack"]),
  from: z.string().nullable(),
  title: z.string(),
  body: z.string().nullable(),
});

const dashboardSchema: z.ZodType<KioskDashboard> = z.object({
  storeId: z.string(),
  storeName: z.string(),
  storeSubtitle: z.string(),
  rvms: z.array(rvmSchema),
  summary: summarySchema,
  nextPickup: nextPickupSchema.nullable(),
  alerts: z.array(alertSchema),
  messages: z.array(messageSchema),
  generatedUtc: z.string(),
});

const tokenSchema: z.ZodType<KioskDeviceToken> = z.object({
  token: z.string(),
  expiresUtc: z.string(),
  storeId: z.string(),
  deviceId: z.string(),
});

// ---- fetchers --------------------------------------------------------------

/**
 * Fetch the live dashboard for a given store.
 *
 * @param storeId the store the kiosk is mounted in.
 * @param token   the device-bound kiosk token acquired via
 *                {@link bootstrapKioskDevice} or loaded from storage.
 * @returns the parsed KioskDashboard.
 * @throws Error with message `"kiosk-api-<status>"` on non-2xx responses.
 *         Callers (typically `useKioskDashboard`) should let React Query
 *         fall back to `previousData` so the UI slides into SCR-111 via
 *         the connectivity detector rather than flashing empty tiles.
 */
export async function fetchKioskDashboard(
  storeId: string,
  token: string,
): Promise<KioskDashboard> {
  const res = await fetch(
    `${PROXY_BASE}/${encodeURIComponent(storeId)}/dashboard`,
    {
      method: "GET",
      headers: {
        accept: "application/json",
        authorization: `KioskDevice ${token}`,
      },
      cache: "no-store",
    },
  );
  if (!res.ok) throw new Error(`kiosk-api-${res.status}`);
  return dashboardSchema.parse(await res.json());
}

/**
 * Lightweight liveness probe used by the connectivity detector. Hitting
 * the proxy (instead of a third-party endpoint) means a successful probe
 * proves the whole path — device → Next.js proxy → backend — is healthy,
 * which is the signal the banner really cares about.
 *
 * Returns the raw Response object so callers can measure latency.
 */
export async function pingKioskApi(token: string): Promise<Response> {
  return fetch(`${PROXY_BASE}/ping`, {
    method: "GET",
    headers: {
      accept: "application/json",
      authorization: `KioskDevice ${token}`,
    },
    cache: "no-store",
  });
}

/**
 * Bootstrap a new kiosk device. Called once per mount — the returned
 * token is persisted in localStorage (not sessionStorage) so a tablet
 * power-cycle doesn't require re-provisioning. Activation code is
 * entered on first boot by the technician; subsequent refreshes use
 * {@link refreshKioskToken}.
 *
 * @param activationCode one-time code issued by the ops console.
 */
export async function bootstrapKioskDevice(
  activationCode: string,
): Promise<KioskDeviceToken> {
  const res = await fetch(`${PROXY_BASE}/auth/device`, {
    method: "POST",
    headers: {
      accept: "application/json",
      "content-type": "application/json",
    },
    body: JSON.stringify({ activationCode }),
  });
  if (!res.ok) throw new Error(`kiosk-bootstrap-${res.status}`);
  return tokenSchema.parse(await res.json());
}

/**
 * Rotate a still-valid token for a fresh one. Called by the client when
 * the current token's `expiresUtc` is within 2h of now. If the backend
 * returns 401 the device must be re-bootstrapped via
 * {@link bootstrapKioskDevice}.
 */
export async function refreshKioskToken(
  currentToken: string,
): Promise<KioskDeviceToken> {
  const res = await fetch(`${PROXY_BASE}/auth/refresh`, {
    method: "POST",
    headers: {
      accept: "application/json",
      authorization: `KioskDevice ${currentToken}`,
    },
  });
  if (!res.ok) throw new Error(`kiosk-refresh-${res.status}`);
  return tokenSchema.parse(await res.json());
}
