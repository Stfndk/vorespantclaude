import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  formatDateMedium,
  formatDateShort,
  formatDateTime,
  formatRelativeDay,
  formatSlotRange,
  formatTime,
  formatWeekday,
  toCopenhagenISODate,
} from "@/lib/store/date-danish";

/**
 * date-danish — all formatters must be locale-stable (da-DK) and timezone
 * stable (Europe/Copenhagen) regardless of the host timezone.
 *
 * Invalid inputs must collapse to "" so callers don't have to guard against
 * "Invalid Date" leaking into the DOM. This contract is load-bearing for
 * the store dashboard, which displays many potentially-null fields.
 */
describe("date-danish — null / undefined / invalid handling", () => {
  const formatters = [
    formatDateMedium,
    formatDateShort,
    formatWeekday,
    formatTime,
    formatDateTime,
    formatRelativeDay,
    toCopenhagenISODate,
  ];

  it.each(formatters)("%p returns empty string for null input", (fmt) => {
    expect(fmt(null)).toBe("");
  });

  it.each(formatters)("%p returns empty string for undefined input", (fmt) => {
    expect(fmt(undefined)).toBe("");
  });

  it.each(formatters)("%p returns empty string for unparseable string", (fmt) => {
    expect(fmt("not a date")).toBe("");
  });

  it.each(formatters)("%p returns empty string for Invalid Date", (fmt) => {
    expect(fmt(new Date("not a date"))).toBe("");
  });
});

describe("date-danish — formatDateMedium (Copenhagen tz)", () => {
  it("renders a summer UTC instant in DK local date", () => {
    // 2026-07-01 22:30 UTC = 2026-07-02 00:30 Copenhagen (CEST +02:00)
    expect(formatDateMedium("2026-07-01T22:30:00Z")).toBe("2. juli 2026");
  });

  it("renders a winter UTC instant in DK local date", () => {
    // 2026-01-01 23:30 UTC = 2026-01-02 00:30 Copenhagen (CET +01:00)
    expect(formatDateMedium("2026-01-01T23:30:00Z")).toBe("2. januar 2026");
  });

  it("accepts a Date instance", () => {
    expect(formatDateMedium(new Date("2026-04-21T09:00:00Z"))).toBe("21. april 2026");
  });
});

describe("date-danish — formatDateShort / formatWeekday / formatTime", () => {
  it("formatDateShort uses the Danish DD.MM.YYYY pattern", () => {
    expect(formatDateShort("2026-04-21T09:00:00Z")).toBe("21.04.2026");
  });

  it("formatWeekday returns the Danish long weekday name", () => {
    // 2026-04-21 is a Tuesday = "tirsdag" in Danish.
    expect(formatWeekday("2026-04-21T09:00:00Z")).toBe("tirsdag");
  });

  it("formatTime uses 24-hour clock in Copenhagen time", () => {
    // 13:00 UTC → 15:00 CEST (summer).
    expect(formatTime("2026-07-01T13:00:00Z")).toBe("15.00");
  });

  it("formatTime respects DST rollover (winter offset is +01:00)", () => {
    // 13:00 UTC → 14:00 CET (winter).
    expect(formatTime("2026-01-15T13:00:00Z")).toBe("14.00");
  });
});

describe("date-danish — formatDateTime", () => {
  it("combines day + month + time in one label", () => {
    // ICU may or may not prefix the time with "kl." depending on locale data
    // version — match on the parts we can rely on instead of the exact
    // punctuation.
    const out = formatDateTime("2026-04-21T08:00:00Z");
    expect(out).toMatch(/21\. april/);
    expect(out).toMatch(/10\.00/); // 08:00 UTC → 10:00 CEST
  });
});

describe("date-danish — formatSlotRange", () => {
  it("renders 'HH.MM – HH.MM' for a distinct range", () => {
    const range = formatSlotRange(
      "2026-04-22T08:30:00Z",
      "2026-04-22T09:00:00Z",
    );
    expect(range).toBe("10.30 – 11.00");
  });

  it("collapses to the single start time when start === end", () => {
    const range = formatSlotRange(
      "2026-04-22T08:30:00Z",
      "2026-04-22T08:30:00Z",
    );
    expect(range).toBe("10.30");
  });

  it("returns empty string when the start time is missing", () => {
    expect(formatSlotRange(null, "2026-04-22T09:00:00Z")).toBe("");
  });

  it("returns just the start when the end time is missing", () => {
    expect(formatSlotRange("2026-04-22T08:30:00Z", null)).toBe("10.30");
  });
});

describe("date-danish — formatRelativeDay", () => {
  // Fake the system clock so "today" is deterministic. Using local midnight
  // keeps the day-diff math stable regardless of the host timezone.
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(2026, 3, 21, 12, 0, 0)); // 21 April 2026, local noon
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("renders 'i dag' for today", () => {
    expect(formatRelativeDay(new Date(2026, 3, 21, 9, 0, 0))).toBe("i dag");
  });

  it("renders 'i morgen' for tomorrow", () => {
    expect(formatRelativeDay(new Date(2026, 3, 22, 9, 0, 0))).toBe("i morgen");
  });

  it("renders 'i går' for yesterday", () => {
    expect(formatRelativeDay(new Date(2026, 3, 20, 9, 0, 0))).toBe("i går");
  });

  it("falls through to the medium date for anything > 1 day out", () => {
    expect(formatRelativeDay(new Date(2026, 3, 25, 9, 0, 0))).toBe("25. april 2026");
  });

  it("falls through to the medium date for > 1 day in the past", () => {
    expect(formatRelativeDay(new Date(2026, 3, 15, 9, 0, 0))).toBe("15. april 2026");
  });
});

describe("date-danish — toCopenhagenISODate", () => {
  it("returns the DK-local calendar day for a UTC input", () => {
    // 2026-07-01 22:30 UTC = 2026-07-02 local — we want the local date.
    expect(toCopenhagenISODate("2026-07-01T22:30:00Z")).toBe("2026-07-02");
  });

  it("returns the DK-local date even near midnight in winter", () => {
    // 2026-01-01 23:30 UTC = 2026-01-02 00:30 CET — local date is 2026-01-02.
    expect(toCopenhagenISODate("2026-01-01T23:30:00Z")).toBe("2026-01-02");
  });

  it("accepts a Date instance", () => {
    expect(toCopenhagenISODate(new Date("2026-04-21T00:00:00Z"))).toBe("2026-04-21");
  });

  it("output is always zero-padded (YYYY-MM-DD shape)", () => {
    const iso = toCopenhagenISODate("2026-03-05T10:00:00Z");
    expect(iso).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(iso).toBe("2026-03-05");
  });

  it("survives the Copenhagen DST spring-forward boundary", () => {
    // 2026-03-29 — clocks jump 02:00 → 03:00 local. A UTC time that lands on
    // either side must still resolve to the right DK calendar day.
    expect(toCopenhagenISODate("2026-03-29T00:30:00Z")).toBe("2026-03-29"); // 01:30 CET → CEST
    expect(toCopenhagenISODate("2026-03-29T01:30:00Z")).toBe("2026-03-29"); // 03:30 CEST
  });

  it("survives the Copenhagen DST fall-back boundary", () => {
    // 2026-10-25 — clocks jump 03:00 → 02:00 local (extra hour).
    // After fallback the tz is UTC+1, so midnight UTC-to-local math changes.
    expect(toCopenhagenISODate("2026-10-25T00:30:00Z")).toBe("2026-10-25");
    // 23:30 UTC on 25th = 00:30 local on 26th (CET, UTC+1).
    expect(toCopenhagenISODate("2026-10-25T23:30:00Z")).toBe("2026-10-26");
  });
});
