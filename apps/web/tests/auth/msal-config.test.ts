import { describe, it, expect } from "vitest";
import { buildMsalConfig, readMsalConfigEnv, type MsalConfigEnv } from "@/lib/auth/msal-config";
import { encodePersonaState, decodePersonaState, personaFromIssuer } from "@/lib/auth/personas";
import { apiScopes, defaultLoginScopes } from "@/lib/auth/scopes";

const env: MsalConfigEnv = {
  storeClientId: "store-client-id",
  storeAuthority: "https://vorespant.ciamlogin.com/abc/v2.0",
  staffClientId: "staff-client-id",
  staffAuthority: "https://login.microsoftonline.com/def/v2.0",
  redirectUri: "http://localhost:3000/auth-redirect",
  postLogoutUri: "http://localhost:3000/",
};

describe("buildMsalConfig", () => {
  it("wires store persona to External ID client + authority", () => {
    const config = buildMsalConfig("store", env);
    expect(config.auth.clientId).toBe("store-client-id");
    expect(config.auth.authority).toBe("https://vorespant.ciamlogin.com/abc/v2.0");
    expect(config.auth.knownAuthorities).toContain("vorespant.ciamlogin.com");
    expect(config.auth.redirectUri).toBe("http://localhost:3000/auth-redirect");
  });

  it("wires staff persona to the workforce client + authority", () => {
    const config = buildMsalConfig("staff", env);
    expect(config.auth.clientId).toBe("staff-client-id");
    expect(config.auth.authority).toBe("https://login.microsoftonline.com/def/v2.0");
    expect(config.auth.knownAuthorities).toContain("login.microsoftonline.com");
  });

  it("pins MSAL cache to sessionStorage (XSS blast-radius policy)", () => {
    const config = buildMsalConfig("store", env);
    expect(config.cache?.cacheLocation).toBe("sessionStorage");
    expect(config.cache?.storeAuthStateInCookie).toBe(false);
  });
});

describe("readMsalConfigEnv", () => {
  it("throws with a clear message when a required key is missing", () => {
    expect(() => readMsalConfigEnv({})).toThrow(/NEXT_PUBLIC_ENTRA_STORE_CLIENT_ID/);
  });

  it("returns the populated shape when all keys are present", () => {
    const result = readMsalConfigEnv({
      NEXT_PUBLIC_ENTRA_STORE_CLIENT_ID: env.storeClientId,
      NEXT_PUBLIC_ENTRA_STORE_AUTHORITY: env.storeAuthority,
      NEXT_PUBLIC_ENTRA_STAFF_CLIENT_ID: env.staffClientId,
      NEXT_PUBLIC_ENTRA_STAFF_AUTHORITY: env.staffAuthority,
      NEXT_PUBLIC_ENTRA_REDIRECT_URI: env.redirectUri,
      NEXT_PUBLIC_ENTRA_POST_LOGOUT_URI: env.postLogoutUri,
    });
    expect(result).toEqual(env);
  });
});

describe("persona state round-trip", () => {
  it("encodes + decodes persona + returnUrl via MSAL state", () => {
    const state = encodePersonaState("staff", "/hq/notifications?tab=unread");
    const decoded = decodePersonaState(state);
    expect(decoded).toEqual({ persona: "staff", returnUrl: "/hq/notifications?tab=unread" });
  });

  it("returns null for foreign state values", () => {
    expect(decodePersonaState(null)).toBeNull();
    expect(decodePersonaState("something-else")).toBeNull();
    expect(decodePersonaState("vp-persona:not-json")).toBeNull();
    expect(decodePersonaState("vp-persona:" + JSON.stringify({ persona: "admin" }))).toBeNull();
  });

  it("personaFromIssuer recognises both tenants", () => {
    expect(personaFromIssuer("https://vorespant.ciamlogin.com/tid/v2.0")).toBe("store");
    expect(personaFromIssuer("https://login.microsoftonline.com/tid/v2.0")).toBe("staff");
    expect(personaFromIssuer("")).toBeNull();
  });
});

describe("scope sets", () => {
  it("store login requests the External ID API scopes", () => {
    expect(defaultLoginScopes("store")).toEqual([
      "api://vorespant/VorespApi.Read",
      "api://vorespant/VorespApi.Write",
    ]);
    expect(apiScopes("store")).toEqual(defaultLoginScopes("store"));
  });

  it("staff login requests the workforce API scopes", () => {
    expect(defaultLoginScopes("staff")).toEqual([
      "api://vorespant-staff/VorespStaff.KS",
      "api://vorespant-staff/VorespStaff.TSG",
    ]);
    expect(apiScopes("staff")).toEqual(defaultLoginScopes("staff"));
  });
});
