/**
 * Pure helpers for the CS-box count step (SCR-021).
 *
 * All logic here is unit-tested in `tests/unit/counter.test.ts` —
 * keep this module free of React, React Native, and any native
 * module imports.
 */

export const COUNT_MIN = 0;
/** Arbitrary high cap — we never expect more than this many units in a box. */
export const COUNT_MAX = 10_000;

/**
 * Clamp a counter value to the valid range. Non-finite and non-integer
 * inputs (`NaN`, `Infinity`, `1.5`) collapse to `0` — safer than
 * propagating junk into an API call that ends up as the store's receipt.
 */
export function clampCount(value: number): number {
  if (!Number.isFinite(value)) return 0;
  const floored = Math.floor(value);
  if (floored < COUNT_MIN) return COUNT_MIN;
  if (floored > COUNT_MAX) return COUNT_MAX;
  return floored;
}

/**
 * Compute the signed delta between counted and expected along with a
 * percentage. Returns `0` for both when `expected <= 0` to avoid
 * divide-by-zero on fresh boxes that haven't been seeded yet.
 */
export function computeVariance(
  counted: number,
  expected: number,
): { readonly delta: number; readonly percent: number } {
  const c = clampCount(counted);
  if (expected <= 0) return { delta: c, percent: 0 };
  const delta = c - expected;
  const percent = (delta / expected) * 100;
  return { delta, percent: round1(percent) };
}

/**
 * DRS business rule: variances within ±10 % auto-approve without driver
 * sign-off review; anything outside must be flagged to ops.
 */
export const AUTO_APPROVE_VARIANCE_PERCENT = 10;

export function isWithinAutoApprove(variancePercent: number): boolean {
  return Math.abs(variancePercent) <= AUTO_APPROVE_VARIANCE_PERCENT;
}

/** Format a signed delta with a Danish thousands separator. */
export function formatDelta(delta: number): string {
  const sign = delta > 0 ? "+" : delta < 0 ? "−" : "±";
  return `${sign}${formatInt(Math.abs(delta))}`;
}

/** Format a non-negative integer with `.` thousands separators (da-DK). */
export function formatInt(value: number): string {
  const v = Math.max(0, Math.floor(value));
  return v.toLocaleString("da-DK").replace(/,/g, ".");
}

function round1(n: number): number {
  return Math.round(n * 10) / 10;
}
