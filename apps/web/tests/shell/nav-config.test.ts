import { describe, expect, it } from "vitest";
import { navForSection, sectionsForClaims } from "@/lib/shell/nav-config";
import type { TokenClaims } from "@/lib/auth/token-claims";

function claims(overrides: Partial<TokenClaims>): TokenClaims {
  return {
    oid: "oid",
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

describe("navForSection — store", () => {
  it("filters out Personale/Godkendelser for Butiksmedarbejder", () => {
    const groups = navForSection(
      "store",
      claims({ persona: "store", storeRole: "Butiksmedarbejder" }),
    );
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).not.toContain("store-staff");
    expect(items).not.toContain("store-approvals");
    expect(items).toContain("store-today");
    expect(items).toContain("store-alarms");
  });

  it("shows Personale + Godkendelser for Butikschef", () => {
    const groups = navForSection(
      "store",
      claims({ persona: "store", storeRole: "Butikschef" }),
    );
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).toContain("store-staff");
    expect(items).toContain("store-approvals");
  });
});

describe("navForSection — regional", () => {
  it("returns the full region + rapportering set for a Distriktchef", () => {
    const groups = navForSection(
      "regional",
      claims({ persona: "store", storeRole: "Distriktchef" }),
    );
    expect(groups.length).toBe(2);
    const firstGroupItems = groups[0].items.map((i) => i.id);
    expect(firstGroupItems).toContain("regional-escalations");
  });
});

describe("navForSection — hq", () => {
  it("shows Sager + Godkendelser for KS staff", () => {
    const groups = navForSection("hq", claims({ persona: "staff", roles: ["KS"] }));
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).toContain("hq-approvals");
    expect(items).toContain("hq-cases");
  });

  it("hides Sager for Hovedkontor store users (no app role)", () => {
    const groups = navForSection(
      "hq",
      claims({ persona: "store", storeRole: "Hovedkontor" }),
    );
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).toContain("hq-approvals");
    expect(items).not.toContain("hq-cases");
  });

  it("drops the Tilsyn group entirely when no items pass the filter", () => {
    const groups = navForSection(
      "hq",
      claims({ persona: "staff", roles: ["Finance"] }),
    );
    const titles = groups.map((g) => g.title);
    // Finance users see Indsigt + Rapportering but not Tilsyn (no hq-approvals, no hq-cases).
    expect(titles).toContain("Indsigt");
    expect(titles).toContain("Rapportering");
    expect(titles).not.toContain("Tilsyn");
  });
});

describe("navForSection — drs", () => {
  it("TSG sees Sager and RVM but not admin", () => {
    const groups = navForSection("drs", claims({ persona: "staff", roles: ["TSG"] }));
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).toContain("drs-cases");
    expect(items).toContain("drs-rvm");
    expect(items).not.toContain("drs-users");
  });

  it("IT sees admin but not RVM", () => {
    const groups = navForSection("drs", claims({ persona: "staff", roles: ["IT"] }));
    const items = groups.flatMap((g) => g.items.map((i) => i.id));
    expect(items).toContain("drs-users");
    expect(items).toContain("drs-tenants");
    expect(items).toContain("drs-audit");
    expect(items).not.toContain("drs-rvm");
  });
});

describe("sectionsForClaims", () => {
  it("returns store for a Butiksmedarbejder", () => {
    const sections = sectionsForClaims(claims({ persona: "store", storeRole: "Butiksmedarbejder" }));
    expect(sections).toEqual(["store"]);
  });

  it("returns store + regional + hq for a Hovedkontor user", () => {
    const sections = sectionsForClaims(claims({ persona: "store", storeRole: "Hovedkontor" }));
    expect(sections).toContain("store");
    expect(sections).toContain("regional");
    expect(sections).toContain("hq");
    expect(sections).not.toContain("drs");
  });

  it("returns hq + drs for a TSG staffer", () => {
    const sections = sectionsForClaims(claims({ persona: "staff", roles: ["TSG"] }));
    expect(sections).toContain("hq");
    expect(sections).toContain("drs");
    expect(sections).not.toContain("store");
  });

  it("returns [] for a signed-in user with no qualifying role", () => {
    const sections = sectionsForClaims(claims({ persona: "staff", roles: [] }));
    expect(sections).toEqual([]);
  });
});
