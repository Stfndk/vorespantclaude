import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import type { AccountInfo } from "@azure/msal-browser";
import { RequireAuth } from "@/lib/auth/RequireAuth";

/**
 * Tests for `<RequireAuth>`. We mock `next/navigation` + `@azure/msal-react`
 * so the component can be exercised without a real MSAL instance or Next.js
 * router context.
 *
 * The decision-tree is:
 *   (a) not signed in  → redirect to /login
 *   (b) signed in, no claims, missing context → redirect to /onboarding-required
 *   (c) signed in, claims OK, wrong role → redirect to /onboarding-required
 *   (d) signed in, claims OK, role OK   → render children
 */

// ---- router stub -----------------------------------------------------------

const replace = vi.fn();
vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace, push: vi.fn(), back: vi.fn() }),
  usePathname: () => "/store/notifications",
  useSearchParams: () => new URLSearchParams("tab=unread"),
}));

// ---- msal-react stub -------------------------------------------------------

let mockActiveAccount: AccountInfo | null = null;

vi.mock("@azure/msal-react", () => ({
  useMsal: () => ({
    instance: {
      getActiveAccount: () => mockActiveAccount,
    },
    accounts: mockActiveAccount ? [mockActiveAccount] : [],
    inProgress: "none",
  }),
  useIsAuthenticated: () => mockActiveAccount !== null,
}));

// ---- helpers ---------------------------------------------------------------

function encode(payload: object | string): string {
  const json = typeof payload === "string" ? payload : JSON.stringify(payload);
  return Buffer.from(json, "utf-8")
    .toString("base64")
    .replace(/=+$/g, "")
    .replace(/\+/g, "-")
    .replace(/\//g, "_");
}

function makeIdToken(payload: Record<string, unknown>): string {
  return [encode({ alg: "RS256", typ: "JWT" }), encode(payload), encode("sig")].join(".");
}

function makeAccount(opts: {
  persona: "store" | "staff";
  roles?: string[];
  storeIds?: string[];
  storeRole?: string | null;
}): AccountInfo {
  const iss =
    opts.persona === "staff"
      ? "https://login.microsoftonline.com/tid/v2.0"
      : "https://vorespant.ciamlogin.com/tid/v2.0";
  const idToken = makeIdToken({
    iss,
    aud: opts.persona === "staff" ? "api://vorespant-staff" : "api://vorespant",
    oid: "abc",
    roles: opts.roles ?? [],
    store_ids: opts.storeIds ?? [],
    role: opts.storeRole ?? null,
  });
  return {
    homeAccountId: "home-abc",
    environment: iss.replace("https://", "").split("/")[0],
    tenantId: "tid",
    username: "user@example.com",
    localAccountId: "abc",
    idToken,
  } as AccountInfo;
}

// ---- tests -----------------------------------------------------------------

describe("<RequireAuth>", () => {
  beforeEach(() => {
    replace.mockReset();
    mockActiveAccount = null;
  });

  afterEach(() => {
    mockActiveAccount = null;
  });

  it("redirects anonymous visitors to /login with a returnUrl", async () => {
    render(
      <RequireAuth>
        <p>protected</p>
      </RequireAuth>,
    );

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith(
        "/login?returnUrl=" + encodeURIComponent("/store/notifications?tab=unread"),
      );
    });
    expect(screen.queryByText("protected")).not.toBeInTheDocument();
  });

  it("redirects signed-in staff without roles to /onboarding-required", async () => {
    mockActiveAccount = makeAccount({ persona: "staff", roles: [] });

    render(
      <RequireAuth>
        <p>staff-only</p>
      </RequireAuth>,
    );

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith("/onboarding-required");
    });
    expect(screen.queryByText("staff-only")).not.toBeInTheDocument();
  });

  it("renders children for a fully-onboarded store user", () => {
    mockActiveAccount = makeAccount({
      persona: "store",
      storeIds: ["STORE-001"],
      storeRole: "Butikschef",
    });

    render(
      <RequireAuth>
        <p>protected</p>
      </RequireAuth>,
    );

    expect(screen.getByText("protected")).toBeInTheDocument();
    expect(replace).not.toHaveBeenCalled();
  });

  it("respects the `roles` prop — admitting staff with the matching role", () => {
    mockActiveAccount = makeAccount({ persona: "staff", roles: ["KS"] });

    render(
      <RequireAuth roles={["KS", "TSG"]}>
        <p>staff-surface</p>
      </RequireAuth>,
    );

    expect(screen.getByText("staff-surface")).toBeInTheDocument();
    expect(replace).not.toHaveBeenCalled();
  });

  it("respects the `roles` prop — rejecting staff without any matching role", async () => {
    mockActiveAccount = makeAccount({ persona: "staff", roles: ["Finance"] });

    render(
      <RequireAuth roles={["KS", "TSG"]}>
        <p>staff-surface</p>
      </RequireAuth>,
    );

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith("/onboarding-required");
    });
    expect(screen.queryByText("staff-surface")).not.toBeInTheDocument();
  });
});
