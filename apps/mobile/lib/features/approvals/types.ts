/**
 * Wire types for the area-manager approvals queue (SCR-060/061).
 *
 * Mirrors `services/api/src/Vorespant.Application/Approvals/Dtos/*.cs`. An
 * approval item represents a visit where the counted-vs-expected variance
 * exceeded the ±10 % auto-approve window, or a sign-off the driver flagged
 * for manual review.
 */

export type ApprovalStatus = "pending" | "approved" | "rejected" | "expired";

export type ApprovalReason =
  | "variance-exceeded"
  | "driver-flagged"
  | "signature-missing"
  | "late-submission";

export type ApprovalPriority = "normal" | "high";

export interface ApprovalListItem {
  readonly id: string;
  readonly visitId: string;
  readonly storeId: string;
  readonly storeName: string;
  readonly driverName: string;
  readonly totalExpected: number;
  readonly totalCounted: number;
  /** Signed percent delta, rounded to one decimal. +3.2 = 3.2 % over expected. */
  readonly variancePercent: number;
  readonly reason: ApprovalReason;
  readonly priority: ApprovalPriority;
  readonly submittedUtc: string; // ISO8601
  /** SLA deadline for manager response (normally submitted + 24 h). */
  readonly slaDeadlineUtc: string | null;
}

export interface ApprovalCounts {
  readonly pending: number;
  readonly dueSoon: number; // SLA < 2 h
  readonly overdue: number;
}

export interface ApprovalListPayload {
  readonly counts: ApprovalCounts;
  readonly items: readonly ApprovalListItem[];
}

export interface ApprovalRvmLine {
  readonly rvmId: string;
  readonly rvmLabel: string;
  readonly expected: number;
  readonly counted: number;
  readonly variancePercent: number;
  readonly boxes: readonly {
    readonly boxId: string;
    readonly label: string;
    readonly expected: number;
    readonly counted: number;
    readonly note: string | null;
  }[];
}

export interface ApprovalPhoto {
  readonly id: string;
  readonly url: string;
  readonly thumbnailUrl: string | null;
  readonly takenUtc: string;
}

export interface ApprovalDetail {
  readonly id: string;
  readonly status: ApprovalStatus;
  readonly visitId: string;
  readonly storeId: string;
  readonly storeName: string;
  readonly driverName: string;
  readonly driverId: string;
  readonly submittedUtc: string;
  readonly slaDeadlineUtc: string | null;
  readonly reason: ApprovalReason;
  readonly priority: ApprovalPriority;
  readonly totalExpected: number;
  readonly totalCounted: number;
  readonly variancePercent: number;
  readonly signerName: string;
  readonly signaturePngUrl: string | null;
  readonly driverNote: string | null;
  readonly lines: readonly ApprovalRvmLine[];
  readonly photos: readonly ApprovalPhoto[];
  readonly history: readonly {
    readonly atUtc: string;
    readonly actor: string;
    readonly action: string;
    readonly note: string | null;
  }[];
}

export interface ApprovalDecisionPayload {
  readonly decision: "approve" | "reject";
  readonly note: string | null;
  /**
   * When the manager overrides individual line counts before approving.
   * Omit or pass an empty array to accept the driver's numbers.
   */
  readonly adjustments?: readonly {
    readonly boxId: string;
    readonly counted: number;
  }[];
}

export interface ApprovalDecisionResponse {
  readonly id: string;
  readonly status: ApprovalStatus;
  readonly decidedUtc: string;
}
