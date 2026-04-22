import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  clearKioskToken,
  isKioskTokenExpired,
  readKioskToken,
  shouldRefreshKioskToken,
  writeKioskToken,
} from "@/lib/kiosk/kiosk-auth";
import type { KioskDeviceToken } from "@/types/kiosk";

/**
 * Token lifecycle tests. Expiry handling is the hot path — a bug here
 * means tablets either log out prematurely or hold dead tokens forever.
 */

function makeToken(
  overrides: Partial<KioskDeviceToken> = {},
): KioskDeviceToken {
  return {
    token: "jwt.example.token",
    expiresUtc: "2026-04-23T10:00:00Z",
    storeId: "store-123",
    deviceId: "device-abc",
    ...overrides,
  };
}

beforeEach(() => {
  window.localStorage.clear();
});
afterEach(() => {
  window.localStorage.clear();
});

describe("readKioskToken", () => {
  it("returns null when nothing is stored", () => {
    expect(readKioskToken()).toBeNull();
  });

  it("round-trips a valid token", () => {
    const t = makeToken();
    writeKioskToken(t);
    expect(readKioskToken()).toEqual(t);
  });

  it("returns null when the stored blob is malformed", () => {
    window.localStorage.setItem("vorespant.kiosk.device.v1", "{not json");
    expect(readKioskToken()).toBeNull();
  });

  it("returns null when required fields are missing", () => {
    window.localStorage.setItem(
      "vorespant.kiosk.device.v1",
      JSON.stringify({ token: "x" }),
    );
    expect(readKioskToken()).toBeNull();
  });
});

describe("clearKioskToken", () => {
  it("wipes the stored token", () => {
    writeKioskToken(makeToken());
    clearKioskToken();
    expect(readKioskToken()).toBeNull();
  });
});

describe("shouldRefreshKioskToken", () => {
  it("returns false for null tokens", () => {
    expect(shouldRefreshKioskToken(null)).toBe(false);
  });

  it("returns true for tokens with unparseable expiry", () => {
    const t = makeToken({ expiresUtc: "not-a-date" });
    expect(shouldRefreshKioskToken(t)).toBe(true);
  });

  it("returns true when within the refresh threshold (2 h)", () => {
    const now = new Date("2026-04-22T10:00:00Z");
    // Expires in 90 minutes — inside 2h window.
    const t = makeToken({ expiresUtc: "2026-04-22T11:30:00Z" });
    expect(shouldRefreshKioskToken(t, now)).toBe(true);
  });

  it("returns false when outside the refresh threshold", () => {
    const now = new Date("2026-04-22T10:00:00Z");
    // Expires in 3h — outside 2h window.
    const t = makeToken({ expiresUtc: "2026-04-22T13:00:00Z" });
    expect(shouldRefreshKioskToken(t, now)).toBe(false);
  });

  it("returns true for already-expired tokens", () => {
    const now = new Date("2026-04-22T10:00:00Z");
    const t = makeToken({ expiresUtc: "2026-04-22T09:00:00Z" });
    expect(shouldRefreshKioskToken(t, now)).toBe(true);
  });
});

describe("isKioskTokenExpired", () => {
  it("returns true for null tokens", () => {
    expect(isKioskTokenExpired(null)).toBe(true);
  });

  it("returns true for tokens with unparseable expiry", () => {
    const t = makeToken({ expiresUtc: "not-a-date" });
    expect(isKioskTokenExpired(t)).toBe(true);
  });

  it("returns false when the expiry is in the future", () => {
    const now = new Date("2026-04-22T10:00:00Z");
    const t = makeToken({ expiresUtc: "2026-04-22T11:00:00Z" });
    expect(isKioskTokenExpired(t, now)).toBe(false);
  });

  it("returns true at or past expiry", () => {
    const now = new Date("2026-04-22T10:00:00Z");
    expect(
      isKioskTokenExpired(
        makeToken({ expiresUtc: "2026-04-22T10:00:00Z" }),
        now,
      ),
    ).toBe(true);
    expect(
      isKioskTokenExpired(
        makeToken({ expiresUtc: "2026-04-22T09:59:59Z" }),
        now,
      ),
    ).toBe(true);
  });
});
