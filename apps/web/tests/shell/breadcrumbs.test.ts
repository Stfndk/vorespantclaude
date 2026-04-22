import { describe, expect, it } from "vitest";
import { computeBreadcrumbs } from "@/lib/shell/breadcrumbs";

describe("computeBreadcrumbs", () => {
  it("returns a single root crumb at the section landing page", () => {
    const crumbs = computeBreadcrumbs("/store", "store");
    expect(crumbs).toEqual([{ label: "Butik", href: "/store" }]);
  });

  it("builds a Danish label chain for /store/alarms", () => {
    const crumbs = computeBreadcrumbs("/store/alarms", "store");
    expect(crumbs).toEqual([
      { label: "Butik", href: "/store" },
      { label: "Alarmer", href: "" }, // leaf is inert
    ]);
  });

  it("keeps the intermediate crumb linked when drilling further", () => {
    const crumbs = computeBreadcrumbs("/drs/admin/users", "drs");
    expect(crumbs).toEqual([
      { label: "DRS", href: "/drs" },
      { label: "Administration", href: "/drs/admin" },
      { label: "Brugere", href: "" },
    ]);
  });

  it("drops id-shaped segments (STORE-001, digits, GUIDs)", () => {
    const guid = "11111111-2222-3333-4444-555555555555";
    const crumbs = computeBreadcrumbs(`/regional/stores/STORE-001/visits/${guid}`, "regional");
    const labels = crumbs.map((c) => c.label);
    expect(labels).toEqual(["Region", "Butikker"]);
    // The leaf remaining crumb is "Butikker" because the id segment is dropped
    expect(crumbs[crumbs.length - 1].href).toBe("");
  });

  it("humanises unknown segments as a fallback", () => {
    const crumbs = computeBreadcrumbs("/store/custom-section", "store");
    expect(crumbs[crumbs.length - 1].label).toBe("Custom Section");
  });
});
