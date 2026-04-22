import { describe, expect, it } from "vitest";
import {
  buildSparklinePath,
  seriesExtrema,
  type SparklineInput,
} from "@/lib/regional/sparkline";

/**
 * Sparkline path math — pure functions with no DOM/React.
 *
 * We test the geometry contract (path shape, min/max) rather than the exact
 * pixel positions — that would make the tests brittle without catching real
 * drift. Where we do assert coordinates, it's for the extremes (first / last
 * points, centreline for flat series) which are the interesting cases.
 */

function series(values: readonly number[]): SparklineInput[] {
  return values.map((v, i) => ({
    bucketStartUtc: new Date(2026, 3, 1 + i).toISOString(),
    value: v,
  }));
}

describe("buildSparklinePath — edge cases", () => {
  it("returns empty path strings for an empty input", () => {
    const result = buildSparklinePath([], 100, 20);
    expect(result.linePath).toBe("");
    expect(result.areaPath).toBe("");
    expect(result.min).toBe(0);
    expect(result.max).toBe(0);
  });

  it("returns empty path strings for a single-point input", () => {
    const result = buildSparklinePath(series([5]), 100, 20);
    expect(result.linePath).toBe("");
    expect(result.areaPath).toBe("");
    // But min/max should still reflect the single value so callers can surface it.
    expect(result.min).toBe(5);
    expect(result.max).toBe(5);
  });

  it("renders a flat series as a horizontal centreline", () => {
    // Three identical values should produce a straight horizontal line at
    // the vertical midpoint of the inner box — not snap to the bottom.
    // With height=20, padding=2, inner=16 → centre y = 2 + 8 = 10.
    const result = buildSparklinePath(series([10, 10, 10]), 100, 20, 2);
    expect(result.linePath).toBe("M 0 10 L 50 10 L 100 10");
    expect(result.min).toBe(10);
    expect(result.max).toBe(10);
  });
});

describe("buildSparklinePath — normal series", () => {
  const input = series([0, 5, 10, 5, 0]);

  it("starts the path at x=0 and ends at x=width", () => {
    const { linePath } = buildSparklinePath(input, 200, 40);
    expect(linePath.startsWith("M 0 ")).toBe(true);
    expect(linePath).toContain("L 200 ");
  });

  it("populates min and max accurately", () => {
    const { min, max } = buildSparklinePath(input, 200, 40);
    expect(min).toBe(0);
    expect(max).toBe(10);
  });

  it("produces a closed area path", () => {
    const { areaPath } = buildSparklinePath(input, 200, 40);
    expect(areaPath.endsWith(" Z")).toBe(true);
    // Area path must contain both baseline corners at y=height.
    expect(areaPath).toContain(" 40");
  });

  it("rounds coordinates to a stable 2-decimal precision", () => {
    const { linePath } = buildSparklinePath(series([1, 2, 3]), 100, 30);
    // No digit group should have more than 2 decimals.
    for (const match of linePath.match(/\d+\.\d+/g) ?? []) {
      const [, fraction] = match.split(".");
      expect(fraction.length).toBeLessThanOrEqual(2);
    }
  });
});

describe("seriesExtrema", () => {
  it("returns zeros for empty input", () => {
    expect(seriesExtrema([])).toEqual({ min: 0, max: 0, average: 0 });
  });

  it("calculates min, max and average", () => {
    const result = seriesExtrema(series([1, 3, 5, 7]));
    expect(result.min).toBe(1);
    expect(result.max).toBe(7);
    expect(result.average).toBe(4);
  });

  it("handles negative values", () => {
    const result = seriesExtrema(series([-2, 0, 2]));
    expect(result.min).toBe(-2);
    expect(result.max).toBe(2);
    expect(result.average).toBe(0);
  });
});
