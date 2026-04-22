/**
 * Unit tests for the single-flight refresh manager.
 *
 * We stub the refresh function so no real network I/O happens. The important
 * contract:
 *   - Parallel callers share one in-flight promise.
 *   - Every caller receives the same outcome.
 *   - Once a refresh settles, a subsequent call starts a new cycle.
 *   - `REFRESH_INVALID` is surfaced as kind: "invalid".
 *   - Other errors are surfaced as kind: "transient".
 */

import { RefreshManager } from "../../lib/auth/refresh-manager";

// Avoid loading @/lib/telemetry (which pulls in @sentry/react-native) in
// jest-node. The production import is `@/lib/telemetry` — we stub it.
jest.mock("../../lib/telemetry", () => ({
  addBreadcrumb: jest.fn(),
  captureError: jest.fn(),
  initTelemetry: jest.fn(),
  setTelemetryUser: jest.fn(),
  wrapWithTelemetry: <T>(x: T) => x,
}));

function deferred<T>(): {
  promise: Promise<T>;
  resolve: (v: T) => void;
  reject: (e: unknown) => void;
} {
  let resolve!: (v: T) => void;
  let reject!: (e: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

describe("RefreshManager", () => {
  it("runs a single refresh even when multiple callers race", async () => {
    const refreshFn = jest.fn();
    const d = deferred<{ accessToken: string; refreshToken: string; expiresAt: number; userId: string }>();
    refreshFn.mockImplementation(() => d.promise);

    const mgr = new RefreshManager(refreshFn);

    const a = mgr.refresh("rt-1");
    const b = mgr.refresh("rt-1");
    const c = mgr.refresh("rt-1");

    expect(mgr.isRefreshing()).toBe(true);
    expect(refreshFn).toHaveBeenCalledTimes(1);

    d.resolve({
      accessToken: "at-new",
      refreshToken: "rt-new",
      expiresAt: Date.now() + 3600_000,
      userId: "u-1",
    });

    const [ra, rb, rc] = await Promise.all([a, b, c]);
    expect(ra.ok).toBe(true);
    expect(rb.ok).toBe(true);
    expect(rc.ok).toBe(true);
    if (ra.ok && rb.ok && rc.ok) {
      expect(ra.tokens.accessToken).toBe("at-new");
      expect(rb.tokens.accessToken).toBe("at-new");
      expect(rc.tokens.accessToken).toBe("at-new");
    }
    expect(mgr.isRefreshing()).toBe(false);
  });

  it("starts a new cycle after a previous refresh settles", async () => {
    const refreshFn = jest
      .fn()
      .mockResolvedValueOnce({
        accessToken: "a1",
        refreshToken: "r1",
        expiresAt: 0,
        userId: "u",
      })
      .mockResolvedValueOnce({
        accessToken: "a2",
        refreshToken: "r2",
        expiresAt: 0,
        userId: "u",
      });

    const mgr = new RefreshManager(refreshFn);

    const first = await mgr.refresh("r0");
    const second = await mgr.refresh("r1");

    expect(refreshFn).toHaveBeenCalledTimes(2);
    expect(first.ok && first.tokens.accessToken).toBe("a1");
    expect(second.ok && second.tokens.accessToken).toBe("a2");
  });

  it("surfaces REFRESH_INVALID as kind=invalid", async () => {
    const refreshFn = jest
      .fn()
      .mockRejectedValue(new Error("REFRESH_INVALID"));
    const mgr = new RefreshManager(refreshFn);

    const result = await mgr.refresh("r0");
    expect(result.ok).toBe(false);
    if (!result.ok) expect(result.kind).toBe("invalid");
  });

  it("surfaces other errors as kind=transient", async () => {
    const refreshFn = jest
      .fn()
      .mockRejectedValue(new Error("AUTH_FAILED: 502 bad gateway"));
    const mgr = new RefreshManager(refreshFn);

    const result = await mgr.refresh("r0");
    expect(result.ok).toBe(false);
    if (!result.ok) expect(result.kind).toBe("transient");
  });
});
