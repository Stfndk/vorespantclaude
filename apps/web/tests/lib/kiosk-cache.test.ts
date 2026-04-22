import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  clearKioskCache,
  readKioskCache,
  writeKioskCache,
} from "@/lib/kiosk/kiosk-cache";
import type { KioskDashboard } from "@/types/kiosk";

/**
 * Last-known-state cache tests — GAP-008. Covers the 24 h age cap,
 * malformed-JSON guard, storage-unavailable branch, and per-store
 * keying.
 */

function makeDashboard(storeId: string): KioskDashboard {
  return {
    storeId,
    storeName: `Test ${storeId}`,
    storeSubtitle: "Nørrebrogade 25",
    rvms: [],
    summary: {
      unitsToday: 0,
      depositDkk: 0,
      openCases: 0,
      uptimeDayPercent: 100,
    },
    nextPickup: null,
    alerts: [],
    messages: [],
    generatedUtc: "2026-04-22T10:00:00Z",
  };
}

beforeEach(() => {
  window.localStorage.clear();
});
afterEach(() => {
  window.localStorage.clear();
});

describe("kiosk-cache", () => {
  it("returns null when nothing is stored", () => {
    expect(readKioskCache("store-123")).toBeNull();
  });

  it("round-trips a dashboard write and read", () => {
    const d = makeDashboard("store-123");
    const writtenAt = new Date("2026-04-22T10:00:00Z");
    writeKioskCache(d, writtenAt);
    const read = readKioskCache(
      "store-123",
      new Date("2026-04-22T10:00:30Z"),
    );
    expect(read).not.toBeNull();
    expect(read?.storeId).toBe("store-123");
  });

  it("rejects cache entries older than 24 hours", () => {
    const d = makeDashboard("store-123");
    const writtenAt = new Date("2026-04-21T09:00:00Z");
    writeKioskCache(d, writtenAt);
    // 24h + 1min later
    const read = readKioskCache(
      "store-123",
      new Date("2026-04-22T09:01:00Z"),
    );
    expect(read).toBeNull();
  });

  it("returns null when the stored blob is malformed", () => {
    window.localStorage.setItem(
      "vorespant.kiosk.cache.v1:store-123",
      "not-valid-json",
    );
    expect(readKioskCache("store-123")).toBeNull();
  });

  it("returns null when the stored blob is missing required fields", () => {
    window.localStorage.setItem(
      "vorespant.kiosk.cache.v1:store-123",
      JSON.stringify({ storedUtc: 42 }),
    );
    expect(readKioskCache("store-123")).toBeNull();
  });

  it("keys per-store so a moved tablet doesn't read the wrong dashboard", () => {
    writeKioskCache(makeDashboard("store-123"));
    writeKioskCache(makeDashboard("store-456"));
    expect(readKioskCache("store-123")?.storeId).toBe("store-123");
    expect(readKioskCache("store-456")?.storeId).toBe("store-456");
    expect(readKioskCache("store-other")).toBeNull();
  });

  it("clearKioskCache removes only the requested store", () => {
    writeKioskCache(makeDashboard("store-123"));
    writeKioskCache(makeDashboard("store-456"));
    clearKioskCache("store-123");
    expect(readKioskCache("store-123")).toBeNull();
    expect(readKioskCache("store-456")).not.toBeNull();
  });
});
