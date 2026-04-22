import { describe, it, expect } from "vitest";
import { formatRelativeDa, formatDayHeaderDa } from "@/lib/format-relative";

/**
 * Pure-function tests for the Danish relative-time and day-header formatters.
 *
 * The `now` argument is passed explicitly so we don't need to pin the global
 * clock — each case just declares its own "now" moment.
 */

describe("formatRelativeDa", () => {
  const now = new Date("2026-04-22T07:00:00Z"); // 09:00 Copenhagen summer time

  it('returns "lige nu" for <60 s', () => {
    expect(formatRelativeDa("2026-04-22T06:59:30Z", now)).toBe("lige nu");
  });

  it('returns "X min" for sub-hour deltas', () => {
    expect(formatRelativeDa("2026-04-22T06:45:00Z", now)).toBe("15 min");
  });

  it("returns HH:mm (Copenhagen local) for same-day deltas > 1 h", () => {
    // 02:00 UTC = 04:00 CPH same day
    expect(formatRelativeDa("2026-04-22T02:00:00Z", now)).toBe("04.00");
  });

  it('prefixes "i går HH:mm" for a stamp from the previous Copenhagen day', () => {
    const out = formatRelativeDa("2026-04-21T18:30:00Z", now);
    expect(out).toMatch(/^i går 20\.30$/);
  });

  it("falls back to day+month for older timestamps", () => {
    const out = formatRelativeDa("2026-04-01T12:00:00Z", now);
    // Intl "short" month in da-DK = "apr." (note the trailing dot).
    expect(out).toMatch(/^1\. apr\.?$/);
  });
});

describe("formatDayHeaderDa", () => {
  const now = new Date("2026-04-22T07:00:00Z");

  it('labels the current Copenhagen day as "I dag"', () => {
    expect(formatDayHeaderDa("2026-04-22T05:00:00Z", now)).toMatch(/^I dag · /);
  });

  it('labels the previous Copenhagen day as "I går"', () => {
    expect(formatDayHeaderDa("2026-04-21T18:00:00Z", now)).toMatch(/^I går · /);
  });

  it("labels weekdays within the previous 7 days by capitalised weekday name", () => {
    // 2026-04-16 is a Thursday ("torsdag").
    const out = formatDayHeaderDa("2026-04-16T12:00:00Z", now);
    expect(out).toMatch(/^Torsdag · /);
  });

  it("falls back to full date for older entries", () => {
    const out = formatDayHeaderDa("2026-03-01T12:00:00Z", now);
    expect(out).toMatch(/^1\. marts 2026$/);
  });
});
