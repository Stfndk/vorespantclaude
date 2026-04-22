import type { StoreCompareRow } from "@/types/kpi";

/**
 * Sort direction for the compare table.
 *
 * A third `null` value means "no user override" — the table falls back to
 * alphabetical store name order. Used by the SCR-071 column-header click
 * cycle: unsorted → asc → desc → unsorted.
 */
export type SortDirection = "asc" | "desc" | null;

/**
 * Column identifier being sorted. `"storeName"` is the implicit first column
 * on SCR-071; everything else is a KPI metric id.
 */
export type CompareSortKey = "storeName" | string;

/**
 * Comparator that places `null` values at the end regardless of direction.
 * Null in a KPI column means "no data for this period" — pinning them to the
 * bottom keeps the interesting numbers at the top when sorting desc.
 */
export function compareValues(
  a: number | string | null,
  b: number | string | null,
  direction: "asc" | "desc",
): number {
  if (a === null && b === null) return 0;
  if (a === null) return 1; // nulls last regardless of direction
  if (b === null) return -1;

  if (typeof a === "number" && typeof b === "number") {
    return direction === "asc" ? a - b : b - a;
  }
  // Fall back to case-insensitive string compare — useful for store names.
  const sa = String(a);
  const sb = String(b);
  return direction === "asc" ? sa.localeCompare(sb, "da-DK") : sb.localeCompare(sa, "da-DK");
}

/**
 * Return a new array of rows sorted by the given key + direction.
 *
 * `storeName` sorts by the string column; any other key sorts by
 * `row.values[key]`. `direction: null` restores the default (by store name,
 * ascending).
 */
export function sortCompareRows(
  rows: readonly StoreCompareRow[],
  key: CompareSortKey,
  direction: SortDirection,
): StoreCompareRow[] {
  const working = [...rows];
  if (direction === null) {
    working.sort((a, b) => a.storeName.localeCompare(b.storeName, "da-DK"));
    return working;
  }

  if (key === "storeName") {
    working.sort((a, b) => compareValues(a.storeName, b.storeName, direction));
    return working;
  }

  working.sort((a, b) => compareValues(a.values[key] ?? null, b.values[key] ?? null, direction));
  return working;
}

/**
 * Advance the tri-state sort cycle on a column header click.
 *
 * - Clicking a different column always resets to ascending.
 * - Clicking the same column cycles: asc → desc → null (restore default).
 */
export function nextSort(
  current: { key: CompareSortKey | null; direction: SortDirection },
  clickedKey: CompareSortKey,
): { key: CompareSortKey | null; direction: SortDirection } {
  if (current.key !== clickedKey) {
    return { key: clickedKey, direction: "asc" };
  }
  if (current.direction === "asc") return { key: clickedKey, direction: "desc" };
  if (current.direction === "desc") return { key: null, direction: null };
  return { key: clickedKey, direction: "asc" };
}
