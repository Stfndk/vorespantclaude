import type { ApprovalItem, ApprovalVariance } from "@/types/approvals";

/**
 * Pure helpers for rendering GAP-001 deposit variance data on SCR-061.
 *
 * The backend emits a small JSON payload inside `ApprovalItem.detail` when
 * the approval was raised by the ±10% deposit guardrail. The payload shape
 * is fixed by `Vorespant.Application/Approvals/Dtos/ApprovalVarianceDto.cs`:
 *
 *   {
 *     "kind": "deposit-variance",
 *     "expectedDkk": 1240.50,
 *     "actualDkk": 1390.00,
 *     "percent": 12.05
 *   }
 *
 * We parse defensively — an unknown `kind` or a missing field means the
 * detail isn't GAP-001 metadata and the caller should just render `detail`
 * as free-form text.
 *
 * Every function here is pure — no React, no network, trivially unit-testable.
 * Backs SCR-061 (approval detail) and is exercised by
 * `tests/lib/approvals-format.test.ts`.
 */

const DKK_FORMATTER = new Intl.NumberFormat("da-DK", {
  style: "currency",
  currency: "DKK",
  maximumFractionDigits: 2,
  minimumFractionDigits: 2,
});

const PERCENT_FORMATTER = new Intl.NumberFormat("da-DK", {
  style: "decimal",
  maximumFractionDigits: 1,
  minimumFractionDigits: 1,
});

/**
 * Parse GAP-001 variance metadata out of an approval's `detail` blob.
 *
 * @param detail the raw server `detail` string (possibly null).
 * @returns a typed `ApprovalVariance` if the blob is valid GAP-001 metadata;
 *          `null` if it's missing, malformed, or a different detail kind.
 *
 * @remarks
 * We accept both "percent" as a signed number and as a string (the backend
 * has flipped between the two during development). When `percent` is
 * missing but `expectedDkk`/`actualDkk` are present, we derive it. This
 * keeps the UI resilient to minor backend drift.
 */
export function parseApprovalVariance(detail: string | null): ApprovalVariance | null {
  if (!detail) return null;

  let parsed: unknown;
  try {
    parsed = JSON.parse(detail);
  } catch {
    return null;
  }

  if (!parsed || typeof parsed !== "object") return null;
  const payload = parsed as Record<string, unknown>;
  if (payload.kind !== "deposit-variance") return null;

  const expected = toNumber(payload.expectedDkk);
  const actual = toNumber(payload.actualDkk);
  if (expected === null || actual === null) return null;

  let percent = toNumber(payload.percent);
  if (percent === null) {
    if (expected === 0) return null;
    percent = ((actual - expected) / expected) * 100;
  }

  const absoluteDkk = Math.abs(actual - expected);
  return {
    expectedDkk: expected,
    actualDkk: actual,
    percent,
    absoluteDkk,
    exceedsThreshold: Math.abs(percent) > 10,
  };
}

/**
 * Convenience: extract variance directly from an approval item.
 * Equivalent to `parseApprovalVariance(approval.detail)`.
 */
export function approvalVariance(approval: ApprovalItem): ApprovalVariance | null {
  return parseApprovalVariance(approval.detail);
}

/**
 * Format a DKK amount in the Danish locale (e.g. "1.240,50 kr.").
 * Accepts negative values (rendered as "−1.240,50 kr.").
 */
export function formatDkk(amount: number): string {
  if (!Number.isFinite(amount)) return "—";
  return DKK_FORMATTER.format(amount);
}

/**
 * Format a signed percent to one decimal (e.g. "+12,1 %", "−8,4 %", "0,0 %").
 * Uses a real minus sign (U+2212) rather than a hyphen to match DRS brand
 * typography.
 */
export function formatPercent(percent: number): string {
  if (!Number.isFinite(percent)) return "—";
  const absStr = PERCENT_FORMATTER.format(Math.abs(percent));
  if (percent > 0) return `+${absStr} %`;
  if (percent < 0) return `\u2212${absStr} %`;
  return `${absStr} %`;
}

/**
 * Format the age of a pending approval as a Danish relative phrase
 * (e.g. "for 3 timer siden", "i dag", "i går"). Used in the inbox row and
 * in the "ældste venter siden X" header hint.
 *
 * @param createdUtc ISO timestamp (UTC) from the server.
 * @param now        the reference time; defaults to `new Date()` — injectable
 *                   so tests can pin the clock.
 */
export function formatApprovalAge(createdUtc: string, now: Date = new Date()): string {
  const created = new Date(createdUtc);
  if (Number.isNaN(created.getTime())) return "ukendt";

  const deltaMs = now.getTime() - created.getTime();
  if (deltaMs < 0) return "netop nu";

  const minutes = Math.floor(deltaMs / 60_000);
  if (minutes < 1) return "netop nu";
  if (minutes < 60) return `for ${minutes} min. siden`;

  const hours = Math.floor(minutes / 60);
  if (hours < 24) return hours === 1 ? "for 1 time siden" : `for ${hours} timer siden`;

  const days = Math.floor(hours / 24);
  if (days === 1) return "i går";
  if (days < 7) return `for ${days} dage siden`;

  const weeks = Math.floor(days / 7);
  if (weeks === 1) return "for 1 uge siden";
  return `for ${weeks} uger siden`;
}

/** Narrow helper — coerce a maybe-numeric value to number or null. */
function toNumber(value: unknown): number | null {
  if (typeof value === "number" && Number.isFinite(value)) return value;
  if (typeof value === "string") {
    const parsed = Number(value);
    return Number.isFinite(parsed) ? parsed : null;
  }
  return null;
}
