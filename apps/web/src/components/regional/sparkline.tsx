import { buildSparklinePath, type SparklineInput } from "@/lib/regional/sparkline";

/**
 * Props for {@link Sparkline}.
 */
export interface SparklineProps {
  /** Time-ordered points to render. */
  points: readonly SparklineInput[];
  /** View-box width in px. */
  width: number;
  /** View-box height in px. */
  height: number;
  /** Stroke colour (CSS var or hex). */
  stroke?: string;
  /** Optional fill colour for the area beneath the line. */
  fill?: string;
  /** Fill alpha (0..1). */
  fillOpacity?: number;
  /** Stroke width in px. */
  strokeWidth?: number;
  /** Aria-label if the sparkline should be announced. Default: decorative. */
  label?: string;
}

/**
 * Pure-SVG sparkline. All geometry is computed by `buildSparklinePath` so this
 * component is a thin wrapper — good for snapshot tests and stable output.
 *
 * The path uses `preserveAspectRatio="none"` so the visual width scales with
 * the container. The data-space is always `width × height`.
 */
export function Sparkline({
  points,
  width,
  height,
  stroke = "currentColor",
  fill,
  fillOpacity = 0.15,
  strokeWidth = 2,
  label,
}: SparklineProps) {
  const { linePath, areaPath } = buildSparklinePath(points, width, height);

  if (!linePath) {
    // Not enough data to draw a line — render a flat zero-line so layouts
    // don't jump when the API returns an empty series.
    return (
      <svg
        viewBox={`0 0 ${width} ${height}`}
        preserveAspectRatio="none"
        style={{ width: "100%", height: "100%" }}
        aria-hidden={label ? undefined : true}
        role={label ? "img" : undefined}
        aria-label={label}
      >
        <line
          x1="0"
          y1={height - 2}
          x2={width}
          y2={height - 2}
          stroke="currentColor"
          strokeOpacity="0.2"
          strokeWidth={strokeWidth}
        />
      </svg>
    );
  }

  return (
    <svg
      viewBox={`0 0 ${width} ${height}`}
      preserveAspectRatio="none"
      style={{ width: "100%", height: "100%" }}
      aria-hidden={label ? undefined : true}
      role={label ? "img" : undefined}
      aria-label={label}
    >
      {fill && (
        <path
          d={areaPath}
          fill={fill}
          fillOpacity={fillOpacity}
          data-testid="sparkline-area"
        />
      )}
      <path
        d={linePath}
        fill="none"
        stroke={stroke}
        strokeWidth={strokeWidth}
        strokeLinecap="round"
        strokeLinejoin="round"
        data-testid="sparkline-line"
      />
    </svg>
  );
}
