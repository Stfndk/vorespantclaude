import { describe, it, expect } from "vitest";
import {
  decodeAccessTokenClaims,
  isOnboarded,
  isStaffOnboarded,
  isStoreOnboarded,
} from "@/lib/auth/token-claims";

/**
 * Unit tests for the JWT claims decoder.
 *
 * We build tokens by hand (base64url-encoding a crafted payload) rather than
 * pulling in `jsonwebtoken` — the decoder doesn't verify signatures, so a
 * fake `sig` segment is fine.
 */

function encode(segment: object | string): string {
  const json = typeof segment === "string" ? segment : JSON.stringify(segment);
  return Buffer.from(json, "utf-8")
    .toString("base64")
    .replace(/=+$/g, "")
    .replace(/\+/g, "-")
    .replace(/\//g, "_");
}

function makeToken(payload: Record<string, unknown>): string {
  return [encode({ alg: "RS256", typ: "JWT" }), encode(payload), encode("sig")].join(".");
}

describe("decodeAccessTokenClaims", () => {
  it("maps a staff workforce-tenant token to persona='staff' and pulls roles", () => {
    const token = makeToken({
      iss: "https://login.microsoftonline.com/tid/v2.0",
      aud: "api://vorespant-staff",
      oid: "staff-oid",
      preferred_username: "ks-agent01@dansk-retursystem.dk",
      name: "Agent Et",
      roles: ["KS"],
      scp: "VorespStaff.KS",
      tid: "tid",
    });

    const claims = decodeAccessTokenClaims(token);
    expect(claims).not.toBeNull();
    expect(claims!.persona).toBe("staff");
    expect(claims!.roles).toEqual(["KS"]);
    expect(claims!.preferredUsername).toBe("ks-agent01@dansk-retursystem.dk");
    expect(claims!.storeIds).toEqual([]);
  });

  it("maps an External ID token to persona='store' and picks up custom claims", () => {
    const token = makeToken({
      iss: "https://vorespant.ciamlogin.com/tid/v2.0",
      aud: "api://vorespant",
      oid: "store-oid",
      preferred_username: "butik@example.com",
      name: "Butik Bruger",
      store_ids: ["STORE-001", "STORE-002"],
      chain_id: "Coop",
      role: "Butikschef",
      locale: "da-DK",
    });

    const claims = decodeAccessTokenClaims(token);
    expect(claims).not.toBeNull();
    expect(claims!.persona).toBe("store");
    expect(claims!.roles).toEqual([]);
    expect(claims!.storeIds).toEqual(["STORE-001", "STORE-002"]);
    expect(claims!.chainId).toBe("Coop");
    expect(claims!.storeRole).toBe("Butikschef");
    expect(claims!.locale).toBe("da-DK");
  });

  it("returns null for a malformed token", () => {
    expect(decodeAccessTokenClaims("not-a-jwt")).toBeNull();
    expect(decodeAccessTokenClaims("only.two")).toBeNull();
    expect(decodeAccessTokenClaims("abc.!!!not-base64!!!.sig")).toBeNull();
  });

  it("survives missing optional claims", () => {
    const token = makeToken({
      iss: "https://login.microsoftonline.com/tid/v2.0",
      aud: "api://vorespant-staff",
      sub: "fallback-sub",
    });
    const claims = decodeAccessTokenClaims(token);
    expect(claims!.oid).toBe("fallback-sub");
    expect(claims!.preferredUsername).toBeNull();
    expect(claims!.roles).toEqual([]);
  });
});

describe("onboarding predicates", () => {
  it("treats a staff user with zero roles as not-onboarded", () => {
    const token = makeToken({
      iss: "https://login.microsoftonline.com/tid/v2.0",
      aud: "api://vorespant-staff",
      oid: "x",
      roles: [],
    });
    const claims = decodeAccessTokenClaims(token)!;
    expect(isStaffOnboarded(claims)).toBe(false);
    expect(isOnboarded(claims)).toBe(false);
  });

  it("treats a staff user with at least one role as onboarded", () => {
    const token = makeToken({
      iss: "https://login.microsoftonline.com/tid/v2.0",
      aud: "api://vorespant-staff",
      oid: "x",
      roles: ["Finance"],
    });
    const claims = decodeAccessTokenClaims(token)!;
    expect(isStaffOnboarded(claims)).toBe(true);
    expect(isOnboarded(claims)).toBe(true);
  });

  it("treats a store user missing store_ids as not-onboarded", () => {
    const token = makeToken({
      iss: "https://vorespant.ciamlogin.com/tid/v2.0",
      aud: "api://vorespant",
      oid: "x",
      role: "Butikschef",
    });
    const claims = decodeAccessTokenClaims(token)!;
    expect(isStoreOnboarded(claims)).toBe(false);
    expect(isOnboarded(claims)).toBe(false);
  });

  it("treats a fully-claimed store user as onboarded", () => {
    const token = makeToken({
      iss: "https://vorespant.ciamlogin.com/tid/v2.0",
      aud: "api://vorespant",
      oid: "x",
      role: "Butikschef",
      store_ids: ["S1"],
    });
    const claims = decodeAccessTokenClaims(token)!;
    expect(isStoreOnboarded(claims)).toBe(true);
    expect(isOnboarded(claims)).toBe(true);
  });
});
