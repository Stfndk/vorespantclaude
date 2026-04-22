/**
 * Wire types for RVM service-case alarms.
 *
 * Alarm codes (`F-NNNN`) are opaque vendor identifiers passed through
 * from the DIS adapter — never synthesise or translate on the client.
 */

export type AlarmSeverity = "p1" | "p2" | "p3";

export type AlarmStatus =
  | "open"
  | "acknowledged"
  | "in-progress"
  | "resolved"
  | "cancelled";

export type AlarmFilter = "open" | "resolved-today" | "mine" | "all";

export interface AlarmListItem {
  readonly id: string;
  readonly code: string;
  readonly title: string;
  readonly description: string;
  readonly rvmId: string;
  readonly storeName: string;
  readonly severity: AlarmSeverity;
  readonly status: AlarmStatus;
  readonly openedAt: string; // ISO8601
  /**
   * SLA deadline for first response. `null` if the alarm has no SLA
   * (e.g. resolved) or if it hasn't been accepted yet.
   */
  readonly slaDeadline: string | null;
  readonly assignee: {
    readonly name: string;
    readonly initials: string;
  } | null;
}

export interface AlarmTimelineEvent {
  readonly at: string; // ISO8601
  readonly kind: "opened" | "acknowledged" | "reset" | "resolved" | "note" | "escalated";
  readonly message: string;
  readonly actor: string | null;
}

export interface AlarmDetail extends AlarmListItem {
  readonly rvm: {
    readonly id: string;
    readonly model: string;
    readonly storeId: string;
    readonly storeName: string;
  };
  readonly errorCode: string;
  readonly timeline: readonly AlarmTimelineEvent[];
  /**
   * GAP-003 — the per-RVM daily remote-reset quota. When `used >= max`
   * the mobile app must prevent further resets and show the "create
   * service case" path instead.
   */
  readonly resetQuota: {
    readonly used: number;
    readonly max: number;
    readonly resetsAt: string; // ISO8601 midnight Europe/Copenhagen
  };
  readonly canRemoteReset: boolean;
}

export type ResetReason =
  | "paper-jam"
  | "panel-unresponsive"
  | "compressor-retry"
  | "other";

export interface RemoteResetRequest {
  readonly reason: ResetReason;
  readonly note?: string;
}

export interface RemoteResetResponse {
  readonly ticketId: string;
  readonly requestedAt: string;
  readonly quotaRemaining: number;
}

export type NewCaseSeverity = "low" | "medium" | "high";

export type NewCaseCategory =
  | "mech-compressor"
  | "elec-panel"
  | "conveyor"
  | "paper"
  | "other";

export interface NewCaseDraft {
  readonly rvmId: string;
  readonly severity: NewCaseSeverity;
  readonly category: NewCaseCategory;
  readonly description: string;
  /** Upload URLs returned by `/api/v1/service-cases/upload-url`. */
  readonly photoIds: readonly string[];
}

export interface NewCaseResponse {
  readonly caseId: string; // SRV-NNNN
  readonly routedTo: string;
  readonly expectedResponseHours: number;
}
