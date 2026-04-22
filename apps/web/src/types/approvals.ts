/**
 * Approvals — shared type definitions.
 *
 * Mirrors the C# DTOs in
 * `services/api/src/Vorespant.Application/Approvals/Dtos/ApprovalDtos.cs`.
 * A matching Zod schema in `lib/approvals-api.ts` validates every response
 * at the browser boundary so drift between backend + frontend surfaces as
 * a loud error, not silent `undefined` in the UI.
 *
 * The approval surface backs journey JRN-007 and the GAP-001 ±10% deposit
 * deviation gate. An approval is raised by store staff (raw visits with a
 * deposit variance outside ±10%) and decided by a Købmand or above.
 */

/** Stable status vocabulary. Matches the server Status field. */
export type ApprovalStatus =
  | "pending"
  | "approved"
  | "rejected"
  | "withdrawn";

/**
 * A single approval request — rendered both in the pending list and on
 * the detail screen. The server already formats Danish copy into `subject`
 * and `reason`; the UI never synthesises new localised text from these.
 */
export interface ApprovalItem {
  id: string;
  storeId: string;
  subject: string;
  reason: string;
  /** Optional free-form detail blob — may contain multi-line text. */
  detail: string | null;
  status: ApprovalStatus | string;
  raisedByUserId: string;
  decidedByUserId: string | null;
  decisionNote: string | null;
  createdUtc: string;
  decidedUtc: string | null;
}

/**
 * Aggregate counters surfaced alongside the pending list. `oldestPendingUtc`
 * is `null` when the queue is empty; the UI uses it to render the
 * "ældste venter siden X" hint in the inbox header.
 */
export interface ApprovalSummary {
  pendingCount: number;
  oldestPendingUtc: string | null;
}

/** Page of approvals + matching summary snapshot. Matches ApprovalListDto. */
export interface ApprovalListPage {
  items: ApprovalItem[];
  summary: ApprovalSummary;
}

/**
 * Structured view of GAP-001 variance metadata parsed out of the server
 * `detail` blob. See {@link parseApprovalVariance} in `lib/approvals-format.ts`.
 *
 * The backend emits a small JSON fragment inside `detail` when the approval
 * was raised by the deposit-variance guardrail; the UI parses it to render
 * the ±10% banner and the side-by-side comparison. If parsing fails, the
 * UI falls back to showing raw `detail` text.
 */
export interface ApprovalVariance {
  expectedDkk: number;
  actualDkk: number;
  /** Signed percent — positive = overdeposit, negative = underdeposit. */
  percent: number;
  /** Absolute DKK delta — always positive for display convenience. */
  absoluteDkk: number;
  /** True when `Math.abs(percent) > 10` — always true for GAP-001-raised items, but UI re-asserts. */
  exceedsThreshold: boolean;
}
