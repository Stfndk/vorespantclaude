/**
 * Wire types for the composite `/api/v1/today` endpoint.
 *
 * The server assembles this payload in a single round-trip so the Today
 * screen (SCR-003) never has to orchestrate four parallel fetches on a
 * retail Wi-Fi connection. Shape is stable across API v1 — any additions
 * must be optional or feature-flagged.
 */

export type RvmStatus = "ok" | "warn" | "error" | "offline";

export interface RvmSummary {
  /** Short label — e.g. `"RVM-A02"`. */
  readonly id: string;
  /** Operational state driving the card's colour + dot. */
  readonly status: RvmStatus;
  /** 0–100. `null` if the RVM has never reported. */
  readonly fillPercent: number | null;
  /**
   * When `status !== "ok"` this is the alarm code (e.g. `"F-1205"`) —
   * otherwise `null`.
   */
  readonly alarmCode: string | null;
  /** Human-readable secondary line; localised by the server. */
  readonly subtitle: string;
}

export interface PickupSummary {
  readonly id: string;
  readonly startsAt: string; // ISO8601
  readonly endsAt: string; // ISO8601
  readonly boxCount: number;
  readonly expectedUnits: number;
  readonly route: string;
  readonly status: "scheduled" | "en-route" | "arrived" | "completed";
  readonly driver: {
    readonly initials: string;
    readonly name: string;
    readonly subtitle: string;
    readonly etaLabel: string | null;
  } | null;
}

export interface ActiveCaseSummary {
  readonly id: string; // SRV-NNNN
  readonly title: string;
  readonly subtitle: string;
  readonly rvmId: string | null;
  readonly severity: "p1" | "p2" | "p3";
}

export interface TodayPayload {
  readonly greeting: {
    readonly firstName: string;
    readonly storeName: string;
    readonly storeId: string;
  };
  readonly nextPickup: PickupSummary | null;
  readonly rvms: readonly RvmSummary[];
  readonly activeCases: readonly ActiveCaseSummary[];
  readonly unreadNotifications: number;
}
