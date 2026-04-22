"use client";

import Link from "next/link";
import { useMemo, useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useRegionOverview, useStoreCompare } from "@/hooks/use-kpi";
import { RangeSelector } from "@/components/regional/range-selector";
import {
  formatKpiValue,
  slaBucket,
  uptimeBucket,
} from "@/lib/regional/kpi-format";
import {
  nextSort,
  sortCompareRows,
  type CompareSortKey,
  type SortDirection,
} from "@/lib/regional/compare-sort";
import type { KpiMetricId, KpiRange } from "@/types/kpi";

/**
 * SCR-071 — Store compare.
 *
 * Up to 10 stores from the active district, laid out as a sortable table:
 * store name (first column) + one column per metric (Uptime / SLA / Units /
 * Open cases / Container fill). Column headers cycle through
 * unsorted → asc → desc → unsorted on click.
 *
 * The Distriktchef opens this page from the region overview via the
 * "Sammenlign butikker" link. By default we preselect up to the first 6
 * stores in the region so the table is useful on first render.
 */
export default function CompareStoresPage() {
  const regionId = useActiveContext((s) => s.activeRegionId);
  const [range, setRange] = useState<KpiRange>("4w");

  const region = useRegionOverview(regionId, range);

  // The currently-selected set. Seeded from the region data once it arrives.
  const [selected, setSelected] = useState<readonly string[] | null>(null);
  const effectiveSelection = useMemo(() => {
    if (selected) return selected;
    if (!region.data) return [];
    return region.data.storeRows.slice(0, 6).map((r) => r.storeId);
  }, [selected, region.data]);

  const compare = useStoreCompare(effectiveSelection, range);

  const [sort, setSort] = useState<{
    key: CompareSortKey | null;
    direction: SortDirection;
  }>({ key: null, direction: null });

  const sortedRows = useMemo(
    () => (compare.data ? sortCompareRows(compare.data.rows, sort.key ?? "storeName", sort.direction) : []),
    [compare.data, sort],
  );

  const metrics = compare.data?.metrics ?? [];

  const toggleStore = (storeId: string) => {
    const current = effectiveSelection;
    if (current.includes(storeId)) {
      if (current.length <= 2) return; // need at least 2 for compare to work
      setSelected(current.filter((id) => id !== storeId));
    } else {
      if (current.length >= 10) return; // API refuses > 10
      setSelected([...current, storeId]);
    }
  };

  return (
    <main className="mx-auto max-w-6xl space-y-6 px-6 py-8 md:px-8">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            Sammenlign butikker
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Vælg op til 10 butikker og se deres nøgletal side om side.
          </p>
        </div>
        <RangeSelector value={range} onChange={setRange} />
      </header>

      {region.isLoading ? (
        <div className="h-16 animate-pulse rounded-drs bg-drs-page" />
      ) : region.data ? (
        <section aria-labelledby="picker-heading">
          <h2
            id="picker-heading"
            className="mb-2 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            Butikker ({effectiveSelection.length}/10 valgt)
          </h2>
          <div className="flex flex-wrap gap-2">
            {region.data.storeRows.map((row) => {
              const active = effectiveSelection.includes(row.storeId);
              return (
                <button
                  key={row.storeId}
                  type="button"
                  onClick={() => toggleStore(row.storeId)}
                  aria-pressed={active}
                  className={[
                    "rounded-drs border px-3 py-1.5 text-sm transition-colors",
                    active
                      ? "border-drs-green bg-drs-green/20 font-bold text-drs-green-dark"
                      : "border-drs-gray-light/40 bg-white text-drs-gray hover:border-drs-green",
                  ].join(" ")}
                >
                  {row.storeName}
                </button>
              );
            })}
          </div>
        </section>
      ) : null}

      {/* Compare table */}
      <section aria-labelledby="compare-heading">
        <h2
          id="compare-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Sammenligning
        </h2>
        {compare.isLoading ? (
          <div className="h-64 animate-pulse rounded-drs bg-drs-page" />
        ) : compare.isError ? (
          <p className="rounded-drs border border-red-300 bg-red-50 p-4 text-sm text-red-700">
            Kunne ikke hente sammenligningsdata.
          </p>
        ) : compare.data ? (
          <div className="overflow-x-auto rounded-drs border border-drs-gray-light/30 bg-white">
            <table className="min-w-full text-sm">
              <thead className="bg-drs-page text-left text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
                <tr>
                  <HeaderCell
                    label="Butik"
                    active={sort.key === "storeName"}
                    direction={sort.key === "storeName" ? sort.direction : null}
                    onClick={() => setSort(nextSort(sort, "storeName"))}
                  />
                  {metrics.map((m) => (
                    <HeaderCell
                      key={m}
                      label={METRIC_LABELS[m]}
                      active={sort.key === m}
                      direction={sort.key === m ? sort.direction : null}
                      onClick={() => setSort(nextSort(sort, m))}
                    />
                  ))}
                </tr>
              </thead>
              <tbody>
                {sortedRows.map((row) => (
                  <tr
                    key={row.storeId}
                    className="border-t border-drs-gray-light/20 hover:bg-drs-page/60"
                  >
                    <td className="px-3 py-2">
                      <Link
                        href={`/store?storeId=${encodeURIComponent(row.storeId)}`}
                        className="font-semibold text-drs-green-dark hover:underline"
                      >
                        {row.storeName}
                      </Link>
                      {row.regionName && (
                        <div className="text-[11px] text-drs-gray-light">{row.regionName}</div>
                      )}
                    </td>
                    {metrics.map((m) => (
                      <CompareCell key={m} metric={m} value={row.values[m] ?? null} />
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
      </section>
    </main>
  );
}

/** Human-readable Danish labels for metric columns. */
const METRIC_LABELS: Record<KpiMetricId, string> = {
  uptime: "Oppetid",
  "units-collected": "Enheder",
  "sla-compliance": "SLA",
  "open-cases": "Åbne sager",
  "container-fill": "Container",
  "reset-count": "Nulstillinger",
};

/** Table header with tri-state sort indicator. */
function HeaderCell({
  label,
  active,
  direction,
  onClick,
}: {
  label: string;
  active: boolean;
  direction: SortDirection;
  onClick: () => void;
}) {
  const arrow = active ? (direction === "asc" ? "▲" : direction === "desc" ? "▼" : "") : "";
  return (
    <th scope="col" className="px-3 py-2">
      <button
        type="button"
        onClick={onClick}
        className="inline-flex items-center gap-1 uppercase tracking-wider hover:text-drs-green-dark"
        aria-sort={active && direction ? (direction === "asc" ? "ascending" : "descending") : "none"}
      >
        {label}
        {arrow && <span aria-hidden="true">{arrow}</span>}
      </button>
    </th>
  );
}

/** Single value cell — colour cue for SLA and uptime; dash for null. */
function CompareCell({ metric, value }: { metric: KpiMetricId; value: number | null }) {
  if (value === null) {
    return (
      <td className="px-3 py-2 text-drs-gray-light" aria-label="Ingen data">
        —
      </td>
    );
  }

  const isPercent = metric === "uptime" || metric === "sla-compliance" || metric === "container-fill";
  const kind = isPercent ? "percent" : "count";
  let tone = "text-drs-gray";
  if (metric === "sla-compliance") {
    const b = slaBucket(value);
    tone = b === "green" ? "text-drs-green-dark font-bold" : b === "amber" ? "text-[#f47e1f] font-bold" : "text-red-600 font-bold";
  } else if (metric === "uptime") {
    const b = uptimeBucket(value);
    tone = b === "green" ? "text-drs-green-dark font-bold" : b === "amber" ? "text-[#f47e1f] font-bold" : "text-red-600 font-bold";
  }

  return (
    <td className={`px-3 py-2 tabular-nums ${tone}`}>
      {formatKpiValue(value, kind)}
      {isPercent && <span className="ml-0.5 text-xs opacity-70">%</span>}
    </td>
  );
}
