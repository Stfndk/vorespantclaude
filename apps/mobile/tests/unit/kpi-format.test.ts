/**
 * Unit tests for KPI formatting helpers (SCR-040 / SCR-041).
 *
 * The helpers are pure — no RN / Expo imports — so they run under plain
 * Jest + jsdom without the expo-jest preset.
 */

import {
  formatInt,
  formatKroner,
  formatPercentDelta,
  percentDelta,
  shortDate,
  windowFor,
} from "@/lib/features/kpi/format";

describe("kpi-format.formatKroner", () => {
  it("converts øre to kroner rounded to the nearest krone", () => {
    expect(formatKroner(100)).toBe("1 kr.");
    expect(formatKroner(149)).toBe("1 kr.");
    expect(formatKroner(150)).toBe("2 kr.");
  });

  it("formats thousands with Danish '.' separators", () => {
    expect(formatKroner(12_345_00)).toBe("12.345 kr.");
    expect(formatKroner(1_234_567_00)).toBe("1.234.567 kr.");
  });

  it("returns '0 kr.' for zero or negative input", () => {
    expect(formatKroner(0)).toBe("0 kr.");
    expect(formatKroner(-500)).toBe("0 kr.");
  });
});

describe("kpi-format.formatInt", () => {
  it("formats integers with Danish thousands separators", () => {
    expect(formatInt(0)).toBe("0");
    expect(formatInt(42)).toBe("42");
    expect(formatInt(1_234)).toBe("1.234");
    expect(formatInt(1_234_567)).toBe("1.234.567");
  });

  it("floors decimals and clamps negatives to zero", () => {
    expect(formatInt(12.9)).toBe("12");
    expect(formatInt(-5)).toBe("0");
    expect(formatInt(-0.1)).toBe("0");
  });

  it("returns '0' for non-finite values", () => {
    expect(formatInt(Number.NaN)).toBe("0");
    expect(formatInt(Number.POSITIVE_INFINITY)).toBe("0");
    expect(formatInt(Number.NEGATIVE_INFINITY)).toBe("0");
  });
});

describe("kpi-format.percentDelta", () => {
  it("returns 0 when the base is zero or negative", () => {
    expect(percentDelta(10, 0)).toBe(0);
    expect(percentDelta(10, -1)).toBe(0);
  });

  it("returns a signed delta rounded to one decimal", () => {
    expect(percentDelta(110, 100)).toBe(10);
    expect(percentDelta(90, 100)).toBe(-10);
    expect(percentDelta(105, 100)).toBe(5);
    // 123 vs 100 = +23 %, already 1-decimal.
    expect(percentDelta(123, 100)).toBe(23);
    // 100 vs 3 = +3233.333... → rounds to 3233.3
    expect(percentDelta(100, 3)).toBeCloseTo(3233.3, 1);
  });

  it("returns 0 when current equals base", () => {
    expect(percentDelta(100, 100)).toBe(0);
  });
});

describe("kpi-format.formatPercentDelta", () => {
  it("renders the zero case with an ± prefix", () => {
    expect(formatPercentDelta(0)).toBe("±0,0 %");
    expect(formatPercentDelta(Number.NaN)).toBe("±0,0 %");
    expect(formatPercentDelta(Number.POSITIVE_INFINITY)).toBe("±0,0 %");
  });

  it("uses '+' for positive deltas", () => {
    expect(formatPercentDelta(12.3)).toBe("+12,3 %");
    expect(formatPercentDelta(5)).toBe("+5,0 %");
  });

  it("uses the Unicode minus (U+2212) for negative deltas", () => {
    const formatted = formatPercentDelta(-12.3);
    expect(formatted).toBe("−12,3 %");
    // Explicitly verify the sign char is U+2212, not ASCII '-' (U+002D).
    expect(formatted.charCodeAt(0)).toBe(0x2212);
    expect(formatted.charCodeAt(0)).not.toBe(0x2d);
  });

  it("renders decimals with a Danish ',' separator", () => {
    expect(formatPercentDelta(1.5)).toBe("+1,5 %");
    expect(formatPercentDelta(-0.4)).toBe("−0,4 %");
  });
});

describe("kpi-format.shortDate", () => {
  it("formats ISO dates as 'D. mmm.'", () => {
    expect(shortDate("2026-04-22")).toMatch(/^22\.\s?apr\.?$/);
    expect(shortDate("2026-01-03")).toMatch(/^3\.\s?jan\.?$/);
    expect(shortDate("2026-12-31")).toMatch(/^31\.\s?dec\.?$/);
  });

  it("returns the raw input when unparseable", () => {
    expect(shortDate("not-a-date")).toBe("not-a-date");
  });
});

describe("kpi-format.windowFor", () => {
  // Fixed anchor so the inclusive window boundaries are deterministic.
  const today = new Date("2026-04-22T09:00:00.000Z");

  it("returns an inclusive 7-day window", () => {
    const { from, to } = windowFor("7d", today);
    expect(to).toBe("2026-04-22");
    // 7 days inclusive → start = today - 6 days = 2026-04-16.
    expect(from).toBe("2026-04-16");
  });

  it("returns an inclusive 30-day window", () => {
    const { from, to } = windowFor("30d", today);
    expect(to).toBe("2026-04-22");
    expect(from).toBe("2026-03-24");
  });

  it("returns an inclusive 90-day window", () => {
    const { from, to } = windowFor("90d", today);
    expect(to).toBe("2026-04-22");
    expect(from).toBe("2026-01-23");
  });

  it("preserves month and year rollovers correctly", () => {
    const jan3 = new Date("2026-01-03T09:00:00.000Z");
    const { from, to } = windowFor("7d", jan3);
    expect(to).toBe("2026-01-03");
    expect(from).toBe("2025-12-28");
  });
});
