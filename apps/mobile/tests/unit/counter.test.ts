import {
  AUTO_APPROVE_VARIANCE_PERCENT,
  COUNT_MAX,
  COUNT_MIN,
  clampCount,
  computeVariance,
  formatDelta,
  formatInt,
  isWithinAutoApprove,
} from "@/lib/features/pickups/counter";

describe("counter.clampCount", () => {
  it("returns 0 for NaN, Infinity and non-finite inputs", () => {
    expect(clampCount(Number.NaN)).toBe(0);
    expect(clampCount(Number.POSITIVE_INFINITY)).toBe(0);
    expect(clampCount(Number.NEGATIVE_INFINITY)).toBe(0);
  });

  it("floors non-integer inputs", () => {
    expect(clampCount(1.5)).toBe(1);
    expect(clampCount(9.999)).toBe(9);
  });

  it("clamps below the minimum to 0", () => {
    expect(clampCount(-1)).toBe(COUNT_MIN);
    expect(clampCount(-100)).toBe(COUNT_MIN);
  });

  it("clamps above the maximum to COUNT_MAX", () => {
    expect(clampCount(10_001)).toBe(COUNT_MAX);
    expect(clampCount(1_000_000)).toBe(COUNT_MAX);
  });

  it("preserves valid integers inside the range", () => {
    expect(clampCount(0)).toBe(0);
    expect(clampCount(42)).toBe(42);
    expect(clampCount(COUNT_MAX)).toBe(COUNT_MAX);
  });
});

describe("counter.computeVariance", () => {
  it("short-circuits when expected is zero or negative", () => {
    expect(computeVariance(12, 0)).toEqual({ delta: 12, percent: 0 });
    expect(computeVariance(5, -3)).toEqual({ delta: 5, percent: 0 });
  });

  it("clamps the counted value before computing", () => {
    // 1.5 → 1 → delta -9 → -90%
    expect(computeVariance(1.5, 10)).toEqual({ delta: -9, percent: -90 });
  });

  it("rounds the percent to one decimal place", () => {
    // 101 over 300 → 33.666...% → 33.7
    expect(computeVariance(401, 300).percent).toBe(33.7);
  });

  it("returns a signed delta matching the direction of the variance", () => {
    expect(computeVariance(120, 100).delta).toBe(20);
    expect(computeVariance(80, 100).delta).toBe(-20);
    expect(computeVariance(100, 100).delta).toBe(0);
  });
});

describe("counter.isWithinAutoApprove", () => {
  it("treats the ±10% boundary as inside the band", () => {
    expect(isWithinAutoApprove(10)).toBe(true);
    expect(isWithinAutoApprove(-10)).toBe(true);
  });

  it("rejects variances strictly outside ±10%", () => {
    expect(isWithinAutoApprove(10.1)).toBe(false);
    expect(isWithinAutoApprove(-10.1)).toBe(false);
    expect(isWithinAutoApprove(42)).toBe(false);
  });

  it("accepts zero variance", () => {
    expect(isWithinAutoApprove(0)).toBe(true);
  });

  it("exposes the boundary constant at 10", () => {
    expect(AUTO_APPROVE_VARIANCE_PERCENT).toBe(10);
  });
});

describe("counter.formatDelta", () => {
  it("uses a plain + for positive deltas", () => {
    expect(formatDelta(12)).toBe("+12");
    expect(formatDelta(1)).toBe("+1");
  });

  it("uses a unicode minus (U+2212) for negative deltas", () => {
    expect(formatDelta(-7)).toBe("−7");
    // Not the ASCII hyphen-minus.
    expect(formatDelta(-7).charCodeAt(0)).toBe(0x2212);
  });

  it("uses ± for zero", () => {
    expect(formatDelta(0)).toBe("±0");
  });

  it("applies Danish thousands separator on the absolute value", () => {
    expect(formatDelta(2500)).toBe("+2.500");
    expect(formatDelta(-12000)).toBe("−12.000");
  });
});

describe("counter.formatInt", () => {
  it("formats with Danish thousands separators (dot)", () => {
    expect(formatInt(1000)).toBe("1.000");
    expect(formatInt(1234567)).toBe("1.234.567");
  });

  it("clamps negative numbers to 0", () => {
    expect(formatInt(-5)).toBe("0");
  });

  it("floors decimals", () => {
    expect(formatInt(9.9)).toBe("9");
  });

  it("returns '0' for zero", () => {
    expect(formatInt(0)).toBe("0");
  });
});
