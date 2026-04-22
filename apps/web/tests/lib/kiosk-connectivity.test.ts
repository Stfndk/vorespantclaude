import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  createConnectivityDetector,
  formatOfflineDuration,
  formatStalePillTime,
} from "@/lib/kiosk/connectivity";

/**
 * Connectivity detector is the pure state machine behind SCR-111.
 * Tests use fake timers + a controllable `probe` + a clock override so
 * we can walk the state machine deterministically without a network.
 */

describe("formatOfflineDuration", () => {
  it("returns an empty string when no offline timestamp is set", () => {
    expect(formatOfflineDuration(null, new Date())).toBe("");
  });

  it("returns seconds only for sub-minute elapsed time", () => {
    const since = new Date("2026-04-22T12:00:00Z");
    const now = new Date("2026-04-22T12:00:27Z");
    expect(formatOfflineDuration(since, now)).toBe("27 s");
  });

  it("returns 'N min SS s' for multi-minute elapsed time", () => {
    const since = new Date("2026-04-22T12:00:00Z");
    const now = new Date("2026-04-22T12:04:12Z");
    expect(formatOfflineDuration(since, now)).toBe("4 min 12 s");
  });

  it("zero-pads the second component", () => {
    const since = new Date("2026-04-22T12:00:00Z");
    const now = new Date("2026-04-22T12:04:05Z");
    expect(formatOfflineDuration(since, now)).toBe("4 min 05 s");
  });

  it("returns empty string when the clock is earlier than offlineSince", () => {
    const since = new Date("2026-04-22T12:00:00Z");
    const now = new Date("2026-04-22T11:59:00Z");
    expect(formatOfflineDuration(since, now)).toBe("");
  });
});

describe("formatStalePillTime", () => {
  it("returns 'Ældre data' for unparseable timestamps", () => {
    expect(formatStalePillTime("not-a-date")).toBe("Ældre data");
  });

  it("says 'netop nu' when the payload is less than a minute old", () => {
    const generated = "2026-04-22T10:00:30Z";
    const now = new Date("2026-04-22T10:00:45Z");
    expect(formatStalePillTime(generated, now)).toBe("Ældre data · netop nu");
  });

  it("includes a Europe/Copenhagen wall-clock timestamp for older payloads", () => {
    // Europe/Copenhagen in April is UTC+2 (CEST). 09:42 UTC → 11:42 local.
    // The Intl separator varies by Node/ICU version ('.' vs ':'); accept both.
    const generated = "2026-04-22T09:42:00Z";
    const now = new Date("2026-04-22T10:00:00Z");
    const formatted = formatStalePillTime(generated, now);
    expect(formatted).toMatch(/^Ældre data · 11[.:]42$/);
  });
});

describe("createConnectivityDetector", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("fires a probe immediately on creation and flips to online on 200", async () => {
    const probe = vi.fn().mockResolvedValue(new Response(null, { status: 200 }));
    const detector = createConnectivityDetector({
      probe,
      intervalMs: 30_000,
      now: () => new Date("2026-04-22T10:00:00Z"),
    });
    // Wait for the immediate probe microtask to settle.
    await vi.runOnlyPendingTimersAsync();
    expect(probe).toHaveBeenCalledTimes(1);
    expect(detector.getState().status).toBe("online");
    detector.stop();
  });

  it("preserves the first offlineSince across multiple misses", async () => {
    let nowTick = new Date("2026-04-22T10:00:00Z").getTime();
    const now = () => new Date(nowTick);
    const probe = vi.fn().mockRejectedValue(new Error("boom"));

    const detector = createConnectivityDetector({
      probe,
      intervalMs: 30_000,
      now,
    });

    // First probe (immediate)
    await vi.runOnlyPendingTimersAsync();
    const firstSince = detector.getState().offlineSince;
    expect(firstSince).toBeInstanceOf(Date);

    // Advance wall clock + trigger the next interval tick.
    nowTick += 30_000;
    await vi.advanceTimersByTimeAsync(30_000);
    const secondSince = detector.getState().offlineSince;
    expect(secondSince?.getTime()).toBe(firstSince?.getTime());
    detector.stop();
  });

  it("clears offlineSince and lifts to online when a probe succeeds", async () => {
    const probe = vi
      .fn()
      .mockRejectedValueOnce(new Error("boom"))
      .mockResolvedValueOnce(new Response(null, { status: 200 }));

    const detector = createConnectivityDetector({
      probe,
      intervalMs: 30_000,
      now: () => new Date("2026-04-22T10:00:00Z"),
    });

    await vi.runOnlyPendingTimersAsync();
    expect(detector.getState().status).toBe("offline");

    await vi.advanceTimersByTimeAsync(30_000);
    expect(detector.getState().status).toBe("online");
    expect(detector.getState().offlineSince).toBeNull();
    detector.stop();
  });

  it("notifies subscribers on state change and stops notifying after unsubscribe", async () => {
    const probe = vi.fn().mockResolvedValue(new Response(null, { status: 200 }));
    const listener = vi.fn();

    const detector = createConnectivityDetector({ probe, intervalMs: 30_000 });
    const off = detector.subscribe(listener);

    await vi.runOnlyPendingTimersAsync();
    expect(listener).toHaveBeenCalled();

    listener.mockClear();
    off();

    await vi.advanceTimersByTimeAsync(30_000);
    expect(listener).not.toHaveBeenCalled();
    detector.stop();
  });
});
