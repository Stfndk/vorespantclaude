/**
 * Unit tests for the deep-link resolver + payload extractor.
 *
 * We mock `expo-linking` and `expo-router` so the helpers can be exercised
 * outside the Expo runtime. The allow-list in `deep-link.ts` is the central
 * defence against phishing pushes, so every rejection path gets explicit
 * coverage.
 */

// --- Mocks ------------------------------------------------------------
//
// `expo-linking` is replaced with a tiny parser that mirrors the subset of
// `Linking.parse` we actually use (scheme + path + queryParams). The real
// implementation drags in native modules that don't load under plain jest.

jest.mock("expo-linking", () => ({
  parse: (url: string) => {
    const m = /^([a-z][a-z0-9+.-]*):\/\/([^?]*)(?:\?(.*))?$/i.exec(url);
    if (!m) return { scheme: null, path: null, queryParams: {} };
    const [, scheme, path, qs] = m;
    const queryParams: Record<string, string> = {};
    if (qs) {
      for (const pair of qs.split("&")) {
        const [k, v] = pair.split("=");
        if (k) queryParams[decodeURIComponent(k)] = decodeURIComponent(v ?? "");
      }
    }
    return { scheme, path: path ?? null, queryParams };
  },
}));

const pushMock = jest.fn();
jest.mock("expo-router", () => ({
  router: { push: (...args: unknown[]) => pushMock(...args) },
}));

const breadcrumbMock = jest.fn();
jest.mock("@/lib/telemetry", () => ({
  addBreadcrumb: (...args: unknown[]) => breadcrumbMock(...args),
}));

import {
  extractDeepLink,
  navigateToDeepLink,
  resolveDeepLink,
  VORESPANT_SCHEME,
} from "@/lib/notifications/deep-link";

beforeEach(() => {
  pushMock.mockReset();
  breadcrumbMock.mockReset();
});

describe("resolveDeepLink", () => {
  it("accepts a vorespant:// URL with an allow-listed prefix", () => {
    expect(resolveDeepLink("vorespant://alarms/alarm_8f3a")).toBe(
      "/alarms/alarm_8f3a",
    );
    expect(resolveDeepLink("vorespant://pickups/p-123")).toBe("/pickups/p-123");
    expect(resolveDeepLink("vorespant://kpi")).toBe("/kpi");
  });

  it("accepts bare paths like /alarms/xyz", () => {
    expect(resolveDeepLink("/alarms/xyz")).toBe("/alarms/xyz");
    expect(resolveDeepLink("/approvals")).toBe("/approvals");
  });

  it("preserves querystrings on allow-listed paths", () => {
    expect(resolveDeepLink("vorespant://alarms?filter=open")).toBe(
      "/alarms?filter=open",
    );
    expect(resolveDeepLink("/notifications?unread=1")).toBe(
      "/notifications?unread=1",
    );
  });

  it("rejects external http(s) URLs", () => {
    expect(resolveDeepLink("http://evil.test/alarms")).toBeNull();
    expect(resolveDeepLink("https://evil.test/approvals")).toBeNull();
  });

  it("rejects foreign schemes", () => {
    expect(resolveDeepLink("notvorespant://alarms/1")).toBeNull();
    expect(resolveDeepLink("javascript://alert(1)")).toBeNull();
  });

  it("rejects paths outside the allow-list", () => {
    expect(resolveDeepLink("/admin/delete-everything")).toBeNull();
    expect(resolveDeepLink("vorespant://settings/eraseall")).toBeNull();
    expect(resolveDeepLink("/alarmsbuttrick")).toBeNull();
  });

  it("rejects empty, nullish, or whitespace-only input", () => {
    expect(resolveDeepLink(null)).toBeNull();
    expect(resolveDeepLink(undefined)).toBeNull();
    expect(resolveDeepLink("")).toBeNull();
    expect(resolveDeepLink("   ")).toBeNull();
  });

  it("accepts the (tabs) group root used by the router", () => {
    expect(resolveDeepLink("/(tabs)")).toBe("/(tabs)");
    expect(resolveDeepLink("vorespant://(tabs)")).toBe("/(tabs)");
  });
});

describe("navigateToDeepLink", () => {
  it("navigates and returns true when the URL resolves", () => {
    const ok = navigateToDeepLink("vorespant://alarms/a-1");
    expect(ok).toBe(true);
    expect(pushMock).toHaveBeenCalledTimes(1);
    expect(pushMock).toHaveBeenCalledWith("/alarms/a-1");
    expect(breadcrumbMock).toHaveBeenCalledWith("deep-link", "navigate", {
      path: "/alarms/a-1",
    });
  });

  it("returns false and drops a rejection breadcrumb for bad URLs", () => {
    const ok = navigateToDeepLink("http://evil.test/alarms");
    expect(ok).toBe(false);
    expect(pushMock).not.toHaveBeenCalled();
    expect(breadcrumbMock).toHaveBeenCalledWith(
      "deep-link",
      "rejected",
      expect.objectContaining({ raw: "http://evil.test/alarms" }),
    );
  });

  it("is a silent no-op for null input", () => {
    expect(navigateToDeepLink(null)).toBe(false);
    expect(pushMock).not.toHaveBeenCalled();
  });
});

describe("extractDeepLink", () => {
  it("prefers the `deepLink` key when present", () => {
    const link = extractDeepLink({
      deepLink: "vorespant://alarms/1",
      url: "vorespant://pickups/2",
    });
    expect(link).toBe("vorespant://alarms/1");
  });

  it("falls back to `url` then `link`", () => {
    expect(extractDeepLink({ url: "vorespant://approvals" })).toBe(
      "vorespant://approvals",
    );
    expect(extractDeepLink({ link: "vorespant://kpi" })).toBe("vorespant://kpi");
  });

  it("returns null for undefined or empty payloads", () => {
    expect(extractDeepLink(undefined)).toBeNull();
    expect(extractDeepLink({})).toBeNull();
    expect(extractDeepLink({ deepLink: "" })).toBeNull();
    expect(extractDeepLink({ deepLink: 42 as unknown as string })).toBeNull();
  });
});

describe("module shape", () => {
  it("exports the canonical URL scheme", () => {
    expect(VORESPANT_SCHEME).toBe("vorespant");
  });
});
