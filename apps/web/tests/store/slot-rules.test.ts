import { describe, expect, it } from "vitest";
import {
  AUTO_APPROVE_CUTOFF_MINUTES,
  describeSlotAvailability,
  isAutoApproveEligible,
  isBeforeAutoApproveCutoff,
  isSlotSelectable,
  slotMinutesFromNow,
} from "@/lib/store/slot-rules";
import type { VisitSlot } from "@/types/visits";

/**
 * Build a {@link VisitSlot} with sensible defaults — each test overrides only
 * the flags it cares about so the branch-under-test reads tightly.
 *
 * The default slot is 72h ahead of `NOW`, available, eligible, with plenty of
 * capacity — i.e. the canonical green-badge case. Tests flip one flag at a
 * time to walk the truth table.
 */
function slot(overrides: Partial<VisitSlot> = {}): VisitSlot {
  return {
    startUtc: new Date("2026-04-25T12:00:00Z").toISOString(),
    endUtc: new Date("2026-04-25T12:30:00Z").toISOString(),
    available: true,
    unavailableReason: null,
    eligibleForAutoApprove: true,
    capacityRemaining: 3,
    capacityTotal: 5,
    ...overrides,
  };
}

// Fixed reference "now" — 2026-04-22 10:00 UTC. All default slots sit 74h
// ahead of this instant, which is comfortably past the 48h cutoff.
const NOW = new Date("2026-04-22T10:00:00Z");

describe("slot-rules — AUTO_APPROVE_CUTOFF_MINUTES", () => {
  it("equals 48 hours expressed in minutes", () => {
    expect(AUTO_APPROVE_CUTOFF_MINUTES).toBe(48 * 60);
  });
});

describe("slot-rules — slotMinutesFromNow", () => {
  it("returns a positive number for future slots", () => {
    const s = slot({ startUtc: "2026-04-22T11:00:00Z" });
    expect(slotMinutesFromNow(s, NOW)).toBeCloseTo(60, 5);
  });

  it("returns a negative number for past slots", () => {
    const s = slot({ startUtc: "2026-04-22T09:00:00Z" });
    expect(slotMinutesFromNow(s, NOW)).toBeCloseTo(-60, 5);
  });

  it("returns NEGATIVE_INFINITY for an unparseable startUtc", () => {
    const s = slot({ startUtc: "not a date" });
    expect(slotMinutesFromNow(s, NOW)).toBe(Number.NEGATIVE_INFINITY);
  });
});

describe("slot-rules — isBeforeAutoApproveCutoff", () => {
  it("is true when slot is > 48h ahead", () => {
    // 48h + 1 min into the future.
    const s = slot({
      startUtc: new Date(NOW.getTime() + (48 * 60 + 1) * 60_000).toISOString(),
    });
    expect(isBeforeAutoApproveCutoff(s, NOW)).toBe(true);
  });

  it("is false when slot is exactly 48h ahead (boundary — strict > comparison)", () => {
    const s = slot({
      startUtc: new Date(NOW.getTime() + 48 * 60 * 60_000).toISOString(),
    });
    expect(isBeforeAutoApproveCutoff(s, NOW)).toBe(false);
  });

  it("is false when slot is < 48h ahead", () => {
    const s = slot({
      startUtc: new Date(NOW.getTime() + 24 * 60 * 60_000).toISOString(),
    });
    expect(isBeforeAutoApproveCutoff(s, NOW)).toBe(false);
  });

  it("is false when slot is in the past", () => {
    const s = slot({
      startUtc: new Date(NOW.getTime() - 3600_000).toISOString(),
    });
    expect(isBeforeAutoApproveCutoff(s, NOW)).toBe(false);
  });
});

describe("slot-rules — isAutoApproveEligible truth table", () => {
  // available × eligibleForAutoApprove × pastCutoff → eligible?
  it.each([
    [true, true, true, true],
    [true, true, false, false],
    [true, false, true, false],
    [false, true, true, false],
    [false, false, false, false],
  ])(
    "available=%s, eligible=%s, >48h=%s → %s",
    (available, eligible, pastCutoff, expected) => {
      const ms =
        NOW.getTime() + (pastCutoff ? 72 : 12) * 60 * 60_000;
      const s = slot({
        available,
        eligibleForAutoApprove: eligible,
        startUtc: new Date(ms).toISOString(),
      });
      expect(isAutoApproveEligible(s, NOW)).toBe(expected);
    },
  );
});

describe("slot-rules — describeSlotAvailability", () => {
  it("returns 'unavailable' when available is false, regardless of capacity", () => {
    const s = slot({ available: false, capacityRemaining: 5 });
    expect(describeSlotAvailability(s, NOW)).toBe("unavailable");
  });

  it("returns 'unavailable' even when close to the auto-approve cutoff", () => {
    const s = slot({
      available: false,
      startUtc: new Date(NOW.getTime() + 72 * 3600_000).toISOString(),
    });
    expect(describeSlotAvailability(s, NOW)).toBe("unavailable");
  });

  it("returns 'full' when capacityRemaining is 0 but slot is otherwise green", () => {
    const s = slot({ capacityRemaining: 0 });
    expect(describeSlotAvailability(s, NOW)).toBe("full");
  });

  it("returns 'full' when capacityRemaining is negative (defensive)", () => {
    const s = slot({ capacityRemaining: -1 });
    expect(describeSlotAvailability(s, NOW)).toBe("full");
  });

  it("returns 'auto-approve' for the canonical green case", () => {
    expect(describeSlotAvailability(slot(), NOW)).toBe("auto-approve");
  });

  it("returns 'approval-req' when the server has flagged eligibility off", () => {
    const s = slot({ eligibleForAutoApprove: false });
    expect(describeSlotAvailability(s, NOW)).toBe("approval-req");
  });

  it("returns 'approval-req' when the slot is within the 48h cutoff", () => {
    const s = slot({
      startUtc: new Date(NOW.getTime() + 24 * 3600_000).toISOString(),
    });
    expect(describeSlotAvailability(s, NOW)).toBe("approval-req");
  });
});

describe("slot-rules — isSlotSelectable", () => {
  it("is true for auto-approve slots", () => {
    expect(isSlotSelectable(slot(), NOW)).toBe(true);
  });

  it("is true for approval-required slots (user can still book — server will queue)", () => {
    const s = slot({ eligibleForAutoApprove: false });
    expect(isSlotSelectable(s, NOW)).toBe(true);
  });

  it("is false for full slots", () => {
    expect(isSlotSelectable(slot({ capacityRemaining: 0 }), NOW)).toBe(false);
  });

  it("is false for unavailable slots", () => {
    expect(isSlotSelectable(slot({ available: false }), NOW)).toBe(false);
  });
});

describe("slot-rules — Copenhagen DST boundary cases", () => {
  // Denmark clocks spring forward on 2026-03-29 at 02:00 local → 03:00 local.
  // A slot at 10:00 local on that day is 08:00 UTC (DST) vs. 09:00 UTC before.
  // The 48h cutoff is about wall-clock minutes elapsed, not wall-clock hours
  // of day — what matters is whether the comparisons hold across the gap.
  it("spring-forward: slot 72h after 'now' is still > 48h (one DST hour is lost)", () => {
    // Now = 28 March 10:00 local (= 09:00 UTC, pre-DST).
    // Slot = 31 March 10:00 local (= 08:00 UTC, post-DST).
    // Real delta = 71 wall-clock hours = still > 48h.
    const nowPre = new Date("2026-03-28T09:00:00Z");
    const s = slot({ startUtc: "2026-03-31T08:00:00Z" });
    expect(isBeforeAutoApproveCutoff(s, nowPre)).toBe(true);
  });

  // Denmark clocks fall back on 2026-10-25 at 03:00 local → 02:00 local.
  it("fall-back: 48.5h wall-clock slot remains past the cutoff after the extra hour", () => {
    const nowPre = new Date("2026-10-24T10:00:00Z");
    // Slot starts 49h of *real* UTC time later → post-fallback.
    const ms = nowPre.getTime() + 49 * 3600_000;
    const s = slot({ startUtc: new Date(ms).toISOString() });
    expect(isBeforeAutoApproveCutoff(s, nowPre)).toBe(true);
  });

  it("uses UTC math throughout — local-time interpretation does not affect the cutoff", () => {
    // Identical delta, different UTC offsets — result must match.
    const now = new Date("2026-01-15T10:00:00Z");
    const summer = new Date("2026-07-15T10:00:00Z");
    const ms = (n: Date) => n.getTime() + 49 * 3600_000;
    expect(
      isBeforeAutoApproveCutoff(slot({ startUtc: new Date(ms(now)).toISOString() }), now),
    ).toBe(true);
    expect(
      isBeforeAutoApproveCutoff(slot({ startUtc: new Date(ms(summer)).toISOString() }), summer),
    ).toBe(true);
  });
});
