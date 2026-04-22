/**
 * Pure-function tests for the MFA challenge OTP helpers. These run in
 * jest-node and don't require the Expo bundler — deliberately scoped so
 * they can execute in pre-commit without a full RN test harness.
 */

import {
  OTP_LENGTH,
  applyKey,
  emptyOtp,
  formatCountdown,
  isComplete,
  joinOtp,
} from "../../lib/auth/otp";

describe("OTP helpers — emptyOtp", () => {
  it("produces an array of the canonical length", () => {
    const slots = emptyOtp();
    expect(slots).toHaveLength(OTP_LENGTH);
    expect(slots.every((s) => s === "")).toBe(true);
  });
});

describe("OTP helpers — applyKey", () => {
  it("writes a single digit and advances focus", () => {
    const { next, focus } = applyKey(emptyOtp(), 0, "8");
    expect(next[0]).toBe("8");
    expect(focus).toBe(0);
  });

  it("strips non-digit characters", () => {
    const { next, focus } = applyKey(emptyOtp(), 0, "A");
    expect(next.every((s) => s === "")).toBe(true);
    expect(focus).toBe(0);
  });

  it("handles paste of a full 6-digit code", () => {
    const { next, focus } = applyKey(emptyOtp(), 0, "847235");
    expect(next.join("")).toBe("847235");
    expect(focus).toBe(OTP_LENGTH - 1);
  });

  it("handles paste of a formatted code (hyphens + spaces)", () => {
    const { next } = applyKey(emptyOtp(), 0, "847-235");
    expect(next.join("")).toBe("847235");
  });

  it("moves focus back on delete", () => {
    const current = ["8", "4", "", "", "", ""];
    const { next, focus } = applyKey(current, 1, "");
    expect(next[1]).toBe("");
    expect(focus).toBe(0);
  });

  it("clamps paste when it overflows past the last slot", () => {
    const { next, focus } = applyKey(emptyOtp(), 4, "987");
    // Writes '9' at 4, '8' at 5, drops '7'.
    expect(next).toEqual(["", "", "", "", "9", "8"]);
    expect(focus).toBe(OTP_LENGTH - 1);
  });
});

describe("OTP helpers — isComplete / joinOtp", () => {
  it("reports incomplete for a partial code", () => {
    expect(isComplete(["8", "4", "7", "", "", ""])).toBe(false);
    expect(joinOtp(["8", "4", "7", "", "", ""])).toBe("");
  });

  it("joins a full code as a single string", () => {
    const full = ["8", "4", "7", "2", "3", "5"];
    expect(isComplete(full)).toBe(true);
    expect(joinOtp(full)).toBe("847235");
  });
});

describe("OTP helpers — formatCountdown", () => {
  it("pads zeros and ceil-clamps negatives", () => {
    expect(formatCountdown(0)).toBe("00:00");
    expect(formatCountdown(-10)).toBe("00:00");
    expect(formatCountdown(9)).toBe("00:09");
    expect(formatCountdown(65)).toBe("01:05");
    expect(formatCountdown(600)).toBe("10:00");
  });
});
