/**
 * SLA helpers shared by the alarm list/detail screens.
 *
 * Keep this module pure — no RN, no fetching. Unit-tested in
 * `tests/unit/sla.test.ts`.
 */

export type SlaState = "ok" | "warning" | "breach" | "none";

/**
 * Decide the traffic-light state for a given SLA deadline.
 *
 * - `null` deadline → `"none"` (no SLA expected for this alarm).
 * - breach: the deadline has already passed.
 * - warning: ≤ 15 min (900 000 ms) until breach.
 * - ok: > 15 min.
 */
export function slaState(deadline: string | null, now: number = Date.now()): SlaState {
  if (deadline === null) return "none";
  const ts = Date.parse(deadline);
  if (Number.isNaN(ts)) return "none";
  const remainingMs = ts - now;
  if (remainingMs < 0) return "breach";
  if (remainingMs <= 15 * 60 * 1000) return "warning";
  return "ok";
}

/**
 * Format the remaining time until an SLA deadline as a compact Danish label.
 *
 * Examples:
 *   formatRemaining("…", now) where deadline is +11 min → "11 min tilbage"
 *   deadline is -3 min → "3 min overskredet"
 *   deadline is +3 h 40 min → "3t 40min tilbage"
 */
export function formatRemaining(deadline: string | null, now: number = Date.now()): string {
  if (deadline === null) return "";
  const ts = Date.parse(deadline);
  if (Number.isNaN(ts)) return "";
  const diff = ts - now;
  const abs = Math.abs(diff);
  const mins = Math.floor(abs / 60_000);
  const hours = Math.floor(mins / 60);
  const rem = mins % 60;
  const core = hours > 0 ? `${hours}t ${rem}min` : `${mins} min`;
  return diff < 0 ? `${core} overskredet` : `${core} tilbage`;
}
