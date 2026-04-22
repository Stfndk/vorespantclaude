import { describe, expect, it } from "vitest";
import {
  formatDecimalDanish,
  formatDeltaLabel,
  formatKpiValue,
  slaBucket,
  uptimeBucket,
} from "@/lib/regional/kpi-format";

/**
 * kpi-format — pure formatting contracts for the regional KPI surface.
 *
 * These tests are load-bearing for SCR-040/041/070/071: a drift here would
 * silently change the value rendered on every KPI card across the product.
 * Keep each test case named after the scenario it documents so the failure
 * message reads as a sentence in the Vitest output.
 */

describe("formatKpiValue", () => {
  it("renders percent values with 1 decimal when fractional, integer otherwise", () => {
    expect(formatKpiValue(95, "percent")).toBe("95");
    expect(formatKpiValue(95.3, "percent")).toBe("95,3");
    expect(formatKpiValue(95.37, "percent")).toBe("95,4");
  });

  it("renders integer counts without compaction below 10k", () => {
    expect(formatKpiValue(9_999, "count")).toBe("9.999");
    expect(formatKpiValue(1_234, "count")).toBe("1.234");
  });

  it("compacts counts at 10k with a 'k' suffix and 0 decimals", () => {
    expect(formatKpiValue(10_000, "count")).toBe("10k");
    expect(formatKpiValue(12_345, "count")).toBe("12k");
  });

  it("compacts counts at 1M with an 'M' suffix", () => {
    // An exact 1M rounds to the integer "1M" because we clamp
    // minimumFractionDigits to 0; 2.3M keeps the fractional part.
    expect(formatKpiValue(1_000_000, "count")).toBe("1M");
    expect(formatKpiValue(2_345_678, "count")).toBe("2,3M");
  });

  it("uses Danish thousands separator (period, not comma)", () => {
    expect(formatKpiValue(1_234, "count")).toContain(".");
    expect(formatKpiValue(1_234, "count")).not.toContain(",");
  });

  it("renders minutes under an hour with an 'm' suffix", () => {
    expect(formatKpiValue(42, "minutes")).toBe("42m");
  });

  it("renders minutes ≥ 60 as hours+minutes", () => {
    expect(formatKpiValue(90, "minutes")).toBe("1t 30m");
    expect(formatKpiValue(120, "minutes")).toBe("2t");
  });

  it("prefixes negative values with the typographic minus", () => {
    expect(formatKpiValue(-5, "percent")).toBe("−5");
  });

  it("returns an em-dash for non-finite values", () => {
    expect(formatKpiValue(Number.NaN, "percent")).toBe("—");
    expect(formatKpiValue(Number.POSITIVE_INFINITY, "count")).toBe("—");
  });
});

describe("formatDeltaLabel", () => {
  it("prefixes positive deltas with ▲ and negative with ▼", () => {
    expect(formatDeltaLabel(2.5)).toBe("▲ 2,5%");
    expect(formatDeltaLabel(-1.2)).toBe("▼ 1,2%");
  });

  it("labels zero deltas with the flat glyph", () => {
    expect(formatDeltaLabel(0)).toBe("± 0%");
  });

  it("drops trailing zeros on integer deltas", () => {
    expect(formatDeltaLabel(3)).toBe("▲ 3%");
  });

  it("returns an em-dash for non-finite deltas", () => {
    expect(formatDeltaLabel(Number.NaN)).toBe("—");
  });
});

describe("formatDecimalDanish", () => {
  it("uses comma as decimal separator", () => {
    expect(formatDecimalDanish(1.5, 1)).toBe("1,5");
  });

  it("respects the maxFrac parameter", () => {
    expect(formatDecimalDanish(1.23456, 2)).toBe("1,23");
  });

  it("returns em-dash for non-finite input", () => {
    expect(formatDecimalDanish(Number.NaN, 2)).toBe("—");
  });
});

describe("slaBucket", () => {
  it("returns green at or above the 95% threshold", () => {
    expect(slaBucket(95)).toBe("green");
    expect(slaBucket(99.9)).toBe("green");
    expect(slaBucket(100)).toBe("green");
  });

  it("returns amber between 85% and 94.9%", () => {
    expect(slaBucket(94.9)).toBe("amber");
    expect(slaBucket(90)).toBe("amber");
    expect(slaBucket(85)).toBe("amber");
  });

  it("returns red below 85%", () => {
    expect(slaBucket(84.9)).toBe("red");
    expect(slaBucket(0)).toBe("red");
  });

  it("returns red for non-finite input", () => {
    expect(slaBucket(Number.NaN)).toBe("red");
  });
});

describe("uptimeBucket", () => {
  it("uses stricter 98% / 95% thresholds than SLA", () => {
    expect(uptimeBucket(98)).toBe("green");
    expect(uptimeBucket(97.9)).toBe("amber");
    expect(uptimeBucket(95)).toBe("amber");
    expect(uptimeBucket(94.9)).toBe("red");
  });
});
