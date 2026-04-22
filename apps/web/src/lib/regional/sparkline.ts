/**
 * Sparkline path math — pure functions so the SVG component is trivially
 * testable (no DOM/React in here).
 *
 * The KPI cards on SCR-040 render a 200×30 sparkline; the trend hero on
 * SCR-041 renders a 600×240 area chart with a second "previous period"
 * overlay. Both shapes come out of {@link buildSparklinePath}.
 */

export interface SparklineInput {
  readonly bucketStartUtc: string;
  readonly value: number;
}

export interface SparklinePathResult {
  /** `M … L …` path for the line itself. */
  linePath: string;
  /** `M … L … L … Z` closed path for the area fill beneath the line. */
  areaPath: string;
  /** Min value in the series (handy for aria-labels). */
  min: number;
  /** Max value in the series. */
  max: number;
}

/**
 * Build an SVG path string for a sparkline.
 *
 * @param points  time-ordered points from the API.
 * @param width   SVG view-box width (points are spaced evenly inside it).
 * @param height  SVG view-box height.
 * @param padding vertical padding in px to stop the line kissing the top/bottom.
 * @returns       `{ linePath, areaPath, min, max }`. Empty or single-point input
 *                produces an empty path string so the component can render
 *                nothing without a null guard.
 */
export function buildSparklinePath(
  points: readonly SparklineInput[],
  width: number,
  height: number,
  padding = 2,
): SparklinePathResult {
  if (points.length < 2) {
    const only = points[0]?.value ?? 0;
    return { linePath: "", areaPath: "", min: only, max: only };
  }

  const values = points.map((p) => p.value);
  const min = Math.min(...values);
  const max = Math.max(...values);
  const range = max - min || 1; // avoid divide-by-zero when the series is flat.

  // Flat series draw as a centred horizontal line rather than snapping to the
  // bottom. This matches what users expect — "flat at 98%" should look flat,
  // not zero.
  const flat = max === min;
  const innerH = height - padding * 2;

  const xStep = width / (points.length - 1);
  const pathCoords = points.map((p, i) => {
    const x = round(i * xStep);
    const y = flat
      ? round(padding + innerH / 2)
      : round(padding + innerH - ((p.value - min) / range) * innerH);
    return { x, y };
  });

  const linePath = pathCoords
    .map((pt, i) => `${i === 0 ? "M" : "L"} ${pt.x} ${pt.y}`)
    .join(" ");

  const first = pathCoords[0];
  const last = pathCoords[pathCoords.length - 1];
  const areaPath = `${linePath} L ${last.x} ${height} L ${first.x} ${height} Z`;

  return { linePath, areaPath, min, max };
}

/** Round to 2 decimals so the SVG string stays compact. */
function round(n: number): number {
  return Math.round(n * 100) / 100;
}

/**
 * Simple min/max extraction helper — used by the trend page for the "lowest
 * point" and "highest point" aux cards.
 */
export function seriesExtrema(
  points: readonly SparklineInput[],
): { min: number; max: number; average: number } {
  if (points.length === 0) return { min: 0, max: 0, average: 0 };
  let min = points[0].value;
  let max = points[0].value;
  let sum = 0;
  for (const p of points) {
    if (p.value < min) min = p.value;
    if (p.value > max) max = p.value;
    sum += p.value;
  }
  return { min, max, average: sum / points.length };
}
