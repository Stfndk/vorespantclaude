import { describe, expect, it } from "vitest";
import {
  compareValues,
  nextSort,
  sortCompareRows,
} from "@/lib/regional/compare-sort";
import type { StoreCompareRow } from "@/types/kpi";

/**
 * compare-sort — sort + tri-state cycle logic for SCR-071.
 *
 * The key contract users depend on is "nulls last regardless of direction" —
 * without that, the compare table shuffles missing data to the top on desc
 * sort, which is noisy and misleading.
 */

function row(
  name: string,
  values: Record<string, number | null>,
  regionName: string | null = null,
): StoreCompareRow {
  return { storeId: name.toLowerCase(), storeName: name, regionName, values };
}

describe("compareValues", () => {
  it("places null values last regardless of direction", () => {
    // asc: null stays at the end
    expect(compareValues(5, null, "asc")).toBeLessThan(0); // 5 before null
    expect(compareValues(null, 5, "asc")).toBeGreaterThan(0);
    // desc: null also stays at the end
    expect(compareValues(5, null, "desc")).toBeLessThan(0);
    expect(compareValues(null, 5, "desc")).toBeGreaterThan(0);
  });

  it("returns 0 when both sides are null", () => {
    expect(compareValues(null, null, "asc")).toBe(0);
    expect(compareValues(null, null, "desc")).toBe(0);
  });

  it("orders numbers ascending when direction is asc", () => {
    expect(compareValues(1, 2, "asc")).toBeLessThan(0);
    expect(compareValues(2, 1, "asc")).toBeGreaterThan(0);
  });

  it("orders numbers descending when direction is desc", () => {
    expect(compareValues(1, 2, "desc")).toBeGreaterThan(0);
    expect(compareValues(2, 1, "desc")).toBeLessThan(0);
  });

  it("uses Danish locale compare for strings", () => {
    // 'å' sorts AFTER 'z' in Danish, not before it as default JS compare would.
    const result = compareValues("å", "z", "asc");
    expect(result).toBeGreaterThan(0);
  });
});

describe("sortCompareRows", () => {
  const rows = [
    row("Netto Vesterbro", { uptime: 99, "open-cases": 2 }, "KBH"),
    row("Rema Østerbro", { uptime: 95, "open-cases": null }, "KBH"),
    row("Aldi Ålborg", { uptime: 97, "open-cases": 1 }, "JYL"),
  ];

  it("returns Danish-alphabetical default sort when direction is null", () => {
    const sorted = sortCompareRows(rows, "storeName", null);
    expect(sorted.map((r) => r.storeName)).toEqual([
      "Aldi Ålborg",
      "Netto Vesterbro",
      "Rema Østerbro",
    ]);
  });

  it("sorts ascending by storeName", () => {
    const sorted = sortCompareRows(rows, "storeName", "asc");
    expect(sorted.map((r) => r.storeName)).toEqual([
      "Aldi Ålborg",
      "Netto Vesterbro",
      "Rema Østerbro",
    ]);
  });

  it("sorts descending by a KPI column", () => {
    const sorted = sortCompareRows(rows, "uptime", "desc");
    expect(sorted.map((r) => r.storeName)).toEqual([
      "Netto Vesterbro", // 99
      "Aldi Ålborg", // 97
      "Rema Østerbro", // 95
    ]);
  });

  it("keeps nulls at the bottom when sorting descending", () => {
    const sorted = sortCompareRows(rows, "open-cases", "desc");
    // Non-null rows first, null last
    expect(sorted[sorted.length - 1].storeName).toBe("Rema Østerbro");
  });

  it("keeps nulls at the bottom when sorting ascending", () => {
    const sorted = sortCompareRows(rows, "open-cases", "asc");
    expect(sorted[sorted.length - 1].storeName).toBe("Rema Østerbro");
  });

  it("does not mutate the original array", () => {
    const copy = [...rows];
    sortCompareRows(rows, "uptime", "desc");
    expect(rows).toEqual(copy);
  });
});

describe("nextSort — tri-state cycle", () => {
  it("clicking a different column resets to ascending", () => {
    const result = nextSort({ key: "storeName", direction: "desc" }, "uptime");
    expect(result).toEqual({ key: "uptime", direction: "asc" });
  });

  it("clicking the same column cycles asc → desc", () => {
    const result = nextSort({ key: "uptime", direction: "asc" }, "uptime");
    expect(result).toEqual({ key: "uptime", direction: "desc" });
  });

  it("clicking the same column cycles desc → unsorted (null/null)", () => {
    const result = nextSort({ key: "uptime", direction: "desc" }, "uptime");
    expect(result).toEqual({ key: null, direction: null });
  });

  it("clicking from the default-unsorted state sorts ascending", () => {
    const result = nextSort({ key: null, direction: null }, "uptime");
    expect(result).toEqual({ key: "uptime", direction: "asc" });
  });
});
