/**
 * Pure helpers for the KPI dashboard. Unit-tested in
 * `tests/unit/kpi-format.test.ts` — keep free of React / RN imports.
 */

/** 1 DKK = 100 øre. */
const ORE_PER_KRONE = 100;

/**
 * Format a raw øre amount as kroner with Danish thousands separators.
 * Drops the sub-kroner part (we never display øre in the dashboard).
 */
export function formatKroner(ore: number): string {
  const kroner = Math.round(ore / ORE_PER_KRONE);
  return `${formatInt(kroner)} kr.`;
}

export function formatInt(value: number): string {
  if (!Number.isFinite(value)) return "0";
  const v = Math.max(0, Math.floor(value));
  return v.toLocaleString("da-DK").replace(/,/g, ".");
}

/**
 * Signed percent delta between two numbers. Returns 0 when base is 0 or
 * negative (avoids divide-by-zero and signed-zero nonsense).
 */
export function percentDelta(current: number, base: number): number {
  if (base <= 0) return 0;
  return round1(((current - base) / base) * 100);
}

/** Format a signed percent using the Unicode minus for negatives. */
export function formatPercentDelta(pct: number): string {
  if (!Number.isFinite(pct) || pct === 0) return "±0,0 %";
  const sign = pct > 0 ? "+" : "−";
  const abs = Math.abs(pct).toFixed(1).replace(".", ",");
  return `${sign}${abs} %`;
}

/** Chop an ISO date into a compact Danish label (e.g. "22. apr."). */
export function shortDate(iso: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  const month = d.toLocaleString("da-DK", { month: "short" }).replace(".", "");
  return `${d.getDate()}. ${month}.`;
}

export type KpiWindowPreset = "7d" | "30d" | "90d";

/** Build a { from, to } window (inclusive) for a preset, ending today. */
export function windowFor(
  preset: KpiWindowPreset,
  today: Date = new Date(),
): { from: string; to: string } {
  const days = preset === "7d" ? 7 : preset === "30d" ? 30 : 90;
  const to = toIsoDate(today);
  const fromD = new Date(today);
  fromD.setDate(fromD.getDate() - (days - 1));
  return { from: toIsoDate(fromD), to };
}

function toIsoDate(d: Date): string {
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, "0");
  const day = String(d.getDate()).padStart(2, "0");
  return `${y}-${m}-${day}`;
}

function round1(n: number): number {
  return Math.round(n * 10) / 10;
}
