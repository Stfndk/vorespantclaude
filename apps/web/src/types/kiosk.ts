/**
 * Kiosk — shared type definitions.
 *
 * Backs SCR-110 (live kiosk dashboard) + SCR-111 (offline last-known-state).
 * Mirrors the API DTOs in
 * `services/api/src/Vorespant.Application/Kiosk/Dtos/KioskDtos.cs`.
 * Zod schemas in `src/lib/kiosk/kiosk-api.ts` validate every response at
 * the browser edge so drift surfaces as an "invalid-response" error rather
 * than a blank tile.
 *
 * @remarks
 * Kiosk is a read-only surface — no mutations here. The tablet is a
 * passive display mounted on the wall; any action the store takes runs
 * from the staff-authenticated /store/* surface on a separate device.
 */

/** Machine health vocabulary mirrored from the server. */
export type KioskRvmStatus = "ok" | "warning" | "critical" | "offline";

/** A single RVM tile on the dashboard. */
export interface KioskRvm {
  /** Machine identifier surfaced to staff (e.g. "RVM-A02"). */
  id: string;
  /** Derived health classification from the server. */
  status: KioskRvmStatus;
  /**
   * Short machine-state code surfaced alongside the status pill — e.g.
   * "OK", "F-1205", "Boks fuld snart". Backend owns the Danish copy so
   * the UI doesn't localize.
   */
  statusLabel: string;
  /** Units accepted since local-day start (06:00 Europe/Copenhagen). */
  unitsToday: number;
  /** Fill percentage 0-100 of the collection box. */
  fillPercent: number;
  /** Which bin (`"1/2"`, `"2/2"`) the machine is currently routing to. */
  binLabel: string;
  /** Optional side-note string; e.g. "Tekniker tilkaldt". */
  note: string | null;
  /** Optional uptime percent (0-100) shown on the right meta column. */
  uptimePercent: number | null;
}

/** Four-card summary strip below the RVM grid. */
export interface KioskSummary {
  unitsToday: number;
  depositDkk: number;
  openCases: number;
  uptimeDayPercent: number;
}

/** Next pickup hero card on the side panel. */
export interface KioskNextPickup {
  scheduledUtc: string;
  driverName: string | null;
  driverInitials: string | null;
  etaText: string | null;
  estimatedUnits: number | null;
  boxCount: number | null;
}

/** Active alert surfaced on the side panel. */
export interface KioskAlert {
  id: string;
  severity: "P1" | "P2" | "P3";
  rvmId: string | null;
  title: string;
  detail: string | null;
  slaMinutesRemaining: number | null;
  openedUtc: string;
}

/** Broadcast/note surface on the side panel. */
export interface KioskMessage {
  id: string;
  kind: "info" | "ack";
  from: string | null;
  title: string;
  body: string | null;
}

/**
 * Full dashboard payload — one fetch renders the entire kiosk surface.
 * The backend bundles the aggregate on purpose so the tablet does a
 * single network round-trip every 30 s (cheap cellular/4G links are
 * common in convenience stores).
 */
export interface KioskDashboard {
  storeId: string;
  storeName: string;
  storeSubtitle: string;
  rvms: KioskRvm[];
  summary: KioskSummary;
  nextPickup: KioskNextPickup | null;
  alerts: KioskAlert[];
  messages: KioskMessage[];
  /**
   * UTC timestamp the server generated this payload. Used by the UI to
   * render "Sidst synkroniseret 11:41:58" and by the stale-pill logic on
   * the offline screen.
   */
  generatedUtc: string;
}

/**
 * Device-bound kiosk token. Issued by
 * `POST /api/v1/kiosk/auth/device` on first boot; rotated every 24h by
 * the client via `POST /api/v1/kiosk/auth/refresh`. The backing table
 * is `vp.KioskDevices`. Tokens carry a `kiosk:read` scope limited to
 * the specific storeId; they cannot pivot to any staff-auth surface.
 */
export interface KioskDeviceToken {
  /** JWT stamped on outgoing kiosk requests. */
  token: string;
  /** ISO UTC expiry. Client must refresh before this crosses now. */
  expiresUtc: string;
  /** Store scope — the token is worthless for any other store. */
  storeId: string;
  /** Opaque device id the backend uses for rotation + revocation. */
  deviceId: string;
}

/** Result of a connectivity probe to /api/ping. */
export interface ConnectivityProbe {
  /** ISO UTC when the probe fired. */
  firedUtc: string;
  /** True if the server replied <2s with 2xx; false otherwise. */
  online: boolean;
  /** How long the probe took in ms; -1 when the probe errored. */
  durationMs: number;
}
