/**
 * Danish-locale KPI formatting helpers — pure functions, safe to call in both
 * server and client components. Deliberately kept separate from `store/date-danish.ts`
 * because these rules are about numbers, not dates.
 *
 * Rules (see SCR-040):
 *   - 1 000s separated by `.` (Danish convention), decimal comma.
 *   - 10 000+ rendered as `12,3k` to stay inside the KPI-card width budget.
 *   - 1 000 000+ rendered as `1,2M`.
 *   - Percents show one decimal place when the value isn't an integer; zero
 *     decimals when it is. Never shows trailing zeros.
 *   - Delta `+1,2%` uses the up/down arrow glyphs (▲/▼) with Danish comma.
 */

export type KpiValueKind = "percent" | "count" | "minutes" | "raw";

/**
 * Format a numeric value for a KPI card or trend hero.
 *
 * @param value raw number from the API.
 * @param kind  tells the formatter how to unit-ify the output.
 * @param unit  optional override (display-only suffix — the component renders
 *              it separately for styling). When omitted and `kind === "percent"`,
 *              no unit is appended — the card renders `%` as a muted sibling.
 */
export function formatKpiValue(value: number, kind: KpiValueKind, unit?: string): string {
  if (!Number.isFinite(value)) return "—";

  const isNegative = value < 0;
  const abs = Math.abs(value);

  let body: string;
  if (kind === "percent") {
    body = formatDecimalDanish(abs, abs % 1 === 0 ? 0 : 1);
  } else if (kind === "count" && abs >= 1_000_000) {
    body = `${formatDecimalDanish(abs / 1_000_000, 1)}M`;
  } else if (kind === "count" && abs >= 10_000) {
    body = `${formatDecimalDanish(abs / 1_000, 0)}k`;
  } else if (kind === "minutes") {
    if (abs >= 60) {
      const hours = Math.floor(abs / 60);
      const minutes = Math.round(abs % 60);
      body = minutes === 0 ? `${hours}t` : `${hours}t ${minutes}m`;
    } else {
      body = `${Math.round(abs)}m`;
    }
  } else {
    body = formatDecimalDanish(abs, abs % 1 === 0 ? 0 : 1);
  }

  const sign = isNegative ? "−" : "";
  return unit ? `${sign}${body} ${unit}` : `${sign}${body}`;
}

/**
 * Format a period-on-period delta for the card's bottom row.
 *
 * Returns the arrow glyph pre-baked — the component only picks the colour
 * class based on the sign.
 */
export function formatDeltaLabel(deltaPercent: number): string {
  if (!Number.isFinite(deltaPercent)) return "—";
  const abs = Math.abs(deltaPercent);
  const body = formatDecimalDanish(abs, abs % 1 === 0 ? 0 : 1);
  if (deltaPercent > 0) return `▲ ${body}%`;
  if (deltaPercent < 0) return `▼ ${body}%`;
  return `± ${body}%`;
}

/**
 * Format a decimal number using Danish punctuation (`.` thousand, `,` decimal).
 * Falls back to `Number.prototype.toLocaleString("da-DK")` but clamps the
 * maximum fraction digits explicitly since locale data versions differ in
 * defaults.
 */
export function formatDecimalDanish(value: number, maximumFractionDigits: number): string {
  if (!Number.isFinite(value)) return "—";
  return value.toLocaleString("da-DK", {
    minimumFractionDigits: 0,
    maximumFractionDigits,
  });
}

/**
 * SLA compliance bucket used by the region overview heatmap.
 *
 * Thresholds come from the ops playbook (see architecture.json §operations):
 *   - green    ≥ 95 %
 *   - amber    85 – 94.9 %
 *   - red      < 85 %
 *
 * @remarks Exported so both the heatmap and the compare-table cell formatter
 * share the same source of truth.
 */
export function slaBucket(value: number): "green" | "amber" | "red" {
  if (!Number.isFinite(value)) return "red";
  if (value >= 95) return "green";
  if (value >= 85) return "amber";
  return "red";
}

/**
 * Uptime bucket — same colours as SLA but with a tighter threshold since
 * RVMs are expected to run 99 %+ during opening hours.
 */
export function uptimeBucket(value: number): "green" | "amber" | "red" {
  if (!Number.isFinite(value)) return "red";
  if (value >= 98) return "green";
  if (value >= 95) return "amber";
  return "red";
}
