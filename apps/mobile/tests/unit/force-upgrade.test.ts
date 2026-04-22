/**
 * Unit tests for the force-upgrade pure helpers.
 *
 * The React hook itself needs the Expo constants runtime so we don't test
 * it here — the CI job in TASK-007 runs the full jest-expo preset and
 * exercises the hook through react-test-renderer.
 */

import {
  compareVersions,
  parseVersion,
  verdictFromResponse,
} from "@/hooks/use-force-upgrade";

describe("force-upgrade.parseVersion", () => {
  it("parses major.minor.patch into a numeric triple", () => {
    expect(parseVersion("1.2.3")).toEqual([1, 2, 3]);
    expect(parseVersion("0.0.1")).toEqual([0, 0, 1]);
    expect(parseVersion("12.34.56")).toEqual([12, 34, 56]);
  });

  it("pads missing segments with zero", () => {
    expect(parseVersion("1")).toEqual([1, 0, 0]);
    expect(parseVersion("2.1")).toEqual([2, 1, 0]);
  });

  it("strips pre-release / build metadata", () => {
    expect(parseVersion("1.2.3-rc.1")).toEqual([1, 2, 3]);
    expect(parseVersion("0.4.0-beta")).toEqual([0, 4, 0]);
  });

  it("treats non-numeric parts as zero rather than NaN", () => {
    expect(parseVersion("1.x.3")).toEqual([1, 0, 3]);
    expect(parseVersion("garbage")).toEqual([0, 0, 0]);
  });
});

describe("force-upgrade.compareVersions", () => {
  it("returns 0 for equal versions (including trailing zeros)", () => {
    expect(compareVersions("1.2.3", "1.2.3")).toBe(0);
    expect(compareVersions("1.2.0", "1.2")).toBe(0);
  });

  it("returns a negative number when the first is older", () => {
    expect(compareVersions("1.2.3", "1.2.4")).toBeLessThan(0);
    expect(compareVersions("1.2.3", "1.3.0")).toBeLessThan(0);
    expect(compareVersions("1.9.9", "2.0.0")).toBeLessThan(0);
  });

  it("returns a positive number when the first is newer", () => {
    expect(compareVersions("1.2.4", "1.2.3")).toBeGreaterThan(0);
    expect(compareVersions("2.0.0", "1.9.9")).toBeGreaterThan(0);
  });
});

describe("force-upgrade.verdictFromResponse", () => {
  it("returns 'ok' when the response is null (fail-open)", () => {
    const v = verdictFromResponse("0.1.0", null);
    expect(v.status).toBe("ok");
    expect(v.minimumVersion).toBeNull();
    expect(v.recommendedVersion).toBeNull();
  });

  it("returns 'required' when current < minimum", () => {
    const v = verdictFromResponse("0.2.0", {
      minimum: "0.3.0",
      recommended: "0.4.0",
      storeUrl: "https://example.test/store",
    });
    expect(v.status).toBe("required");
    expect(v.minimumVersion).toBe("0.3.0");
    expect(v.recommendedVersion).toBe("0.4.0");
    expect(v.storeUrl).toBe("https://example.test/store");
  });

  it("returns 'recommended' when minimum <= current < recommended", () => {
    const v = verdictFromResponse("0.3.0", {
      minimum: "0.3.0",
      recommended: "0.4.0",
      storeUrl: "https://example.test/store",
    });
    expect(v.status).toBe("recommended");
  });

  it("returns 'ok' when current >= recommended", () => {
    const v = verdictFromResponse("0.4.0", {
      minimum: "0.3.0",
      recommended: "0.4.0",
      storeUrl: "https://example.test/store",
    });
    expect(v.status).toBe("ok");
    // Newer than recommended is still "ok".
    const newer = verdictFromResponse("0.9.2", {
      minimum: "0.3.0",
      recommended: "0.4.0",
      storeUrl: "https://example.test/store",
    });
    expect(newer.status).toBe("ok");
  });
});
