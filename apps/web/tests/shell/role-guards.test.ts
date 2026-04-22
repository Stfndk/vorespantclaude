import { describe, expect, it } from "vitest";
import {
  canAccessDrs,
  canAccessHq,
  canAccessRegional,
  canAccessStore,
  hasAnyAppRole,
  isStaff,
  isStorePersona,
  storeRoleAtLeast,
} from "@/lib/auth/role-guards";
import type { TokenClaims } from "@/lib/auth/token-claims";

/**
 * Build a minimal {@link TokenClaims} object for tests — only overrides the
 * fields the test cares about so each case reads tightly.
 */
function claims(overrides: Partial<TokenClaims>): TokenClaims {
  return {
    oid: "test-oid",
    preferredUsername: null,
    name: null,
    iss: "",
    aud: "",
    tid: null,
    roles: [],
    storeIds: [],
    chainId: null,
    storeRole: null,
    locale: null,
    persona: null,
    raw: "",
    ...overrides,
  };
}

describe("role-guards — persona", () => {
  it("isStaff is true only for persona=staff", () => {
    expect(isStaff(claims({ persona: "staff" }))).toBe(true);
    expect(isStaff(claims({ persona: "store" }))).toBe(false);
    expect(isStaff(null)).toBe(false);
  });

  it("isStorePersona is true only for persona=store", () => {
    expect(isStorePersona(claims({ persona: "store" }))).toBe(true);
    expect(isStorePersona(claims({ persona: "staff" }))).toBe(false);
    expect(isStorePersona(null)).toBe(false);
  });
});

describe("role-guards — hasAnyAppRole", () => {
  it("returns false for store-persona users regardless of roles array", () => {
    expect(hasAnyAppRole(claims({ persona: "store", roles: ["KS"] }), ["KS"])).toBe(false);
  });

  it("returns true when required role is present on a staff token", () => {
    expect(hasAnyAppRole(claims({ persona: "staff", roles: ["KS"] }), ["KS", "TSG"])).toBe(true);
  });

  it("returns false when staff token carries no matching role", () => {
    expect(hasAnyAppRole(claims({ persona: "staff", roles: ["Finance"] }), ["KS", "TSG"])).toBe(false);
  });

  it("empty required list accepts any staff account", () => {
    expect(hasAnyAppRole(claims({ persona: "staff", roles: [] }), [])).toBe(true);
  });
});

describe("role-guards — storeRoleAtLeast", () => {
  it.each([
    ["Butiksmedarbejder", "Butiksmedarbejder", true],
    ["Butikschef", "Butiksmedarbejder", true],
    ["Hovedkontor", "Distriktchef", true],
    ["Butiksmedarbejder", "Butikschef", false],
    ["Købmand", "Distriktchef", false],
  ] as const)("storeRole=%s meets min=%s → %s", (role, min, expected) => {
    expect(
      storeRoleAtLeast(claims({ persona: "store", storeRole: role }), min),
    ).toBe(expected);
  });

  it("returns false when storeRole is missing", () => {
    expect(storeRoleAtLeast(claims({ persona: "store", storeRole: null }), "Butikschef")).toBe(false);
  });

  it("returns false for a staff account", () => {
    expect(storeRoleAtLeast(claims({ persona: "staff" }), "Butiksmedarbejder")).toBe(false);
  });
});

describe("role-guards — section access", () => {
  it("canAccessStore accepts any store-persona user", () => {
    expect(canAccessStore(claims({ persona: "store", storeRole: "Butiksmedarbejder" }))).toBe(true);
  });

  it("canAccessStore rejects staff users", () => {
    expect(canAccessStore(claims({ persona: "staff", roles: ["KS"] }))).toBe(false);
  });

  it("canAccessRegional requires Distriktchef or above", () => {
    expect(canAccessRegional(claims({ persona: "store", storeRole: "Købmand" }))).toBe(false);
    expect(canAccessRegional(claims({ persona: "store", storeRole: "Distriktchef" }))).toBe(true);
    expect(canAccessRegional(claims({ persona: "store", storeRole: "Hovedkontor" }))).toBe(true);
  });

  it("canAccessHq accepts Hovedkontor store users and staff with any app role", () => {
    expect(canAccessHq(claims({ persona: "store", storeRole: "Hovedkontor" }))).toBe(true);
    expect(canAccessHq(claims({ persona: "store", storeRole: "Distriktchef" }))).toBe(false);
    expect(canAccessHq(claims({ persona: "staff", roles: ["Finance"] }))).toBe(true);
    expect(canAccessHq(claims({ persona: "staff", roles: [] }))).toBe(false);
  });

  it("canAccessDrs requires TSG or IT", () => {
    expect(canAccessDrs(claims({ persona: "staff", roles: ["TSG"] }))).toBe(true);
    expect(canAccessDrs(claims({ persona: "staff", roles: ["IT"] }))).toBe(true);
    expect(canAccessDrs(claims({ persona: "staff", roles: ["KS"] }))).toBe(false);
    expect(canAccessDrs(claims({ persona: "store", storeRole: "Hovedkontor" }))).toBe(false);
  });
});
