"use client";

import Link from "next/link";
import { useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useRegionOverview } from "@/hooks/use-kpi";
import { KpiCard } from "@/components/regional/kpi-card";
import { RangeSelector } from "@/components/regional/range-selector";
import { SlaHeatmap } from "@/components/regional/sla-heatmap";
import type { KpiRange, RegionEscalation } from "@/types/kpi";
import { formatRelativeDay, formatTime } from "@/lib/store/date-danish";

/**
 * SCR-070 — Regional overview.
 *
 * The Distriktchef's landing page when they click "Distrikt" in the shell nav.
 * Three blocks stacked top-to-bottom:
 *
 *   1. Summary strip — 4 compact KPI cards (district-level aggregates).
 *   2. Body — left column: SLA heatmap of every store in the district;
 *      right column: list of open escalations ordered by severity+age.
 *   3. Footer — direct link to `/regional/compare` for side-by-side analysis.
 *
 * The Distriktchef usually has exactly one region, so we call
 * {@link useRegionOverview} with `regionId = activeRegionId ?? null` and let
 * the backend infer from claims when the local state hasn't been primed.
 */
export default function RegionalOverviewPage() {
  const regionId = useActiveContext((s) => s.activeRegionId);
  const [range, setRange] = useState<KpiRange>("4w");
  const { data, isLoading, isError, refetch } = useRegionOverview(regionId, range);

  return (
    <main className="mx-auto max-w-6xl space-y-8 px-6 py-8 md:px-8">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            {data?.regionName ?? "Distrikt — oversigt"}
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Status pr. {data ? new Date(data.generatedAtUtc).toLocaleString("da-DK") : "…"}
          </p>
        </div>
        <RangeSelector value={range} onChange={setRange} />
      </header>

      {isError && (
        <div className="rounded-drs border border-red-300 bg-red-50 p-4 text-sm text-red-700">
          Kunne ikke hente data for distriktet.{" "}
          <button
            type="button"
            className="font-bold underline"
            onClick={() => {
              void refetch();
            }}
          >
            Prøv igen
          </button>
        </div>
      )}

      {/* Summary strip */}
      <section aria-labelledby="summary-heading">
        <h2
          id="summary-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Nøgletal for distriktet
        </h2>
        {isLoading ? (
          <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
            {Array.from({ length: 4 }).map((_, i) => (
              <div key={i} className="h-24 animate-pulse rounded-drs bg-drs-page" />
            ))}
          </div>
        ) : data ? (
          <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
            {data.summary.map((card) => (
              <KpiCard key={card.metric} card={card} compact />
            ))}
          </div>
        ) : null}
      </section>

      {/* Body: heatmap + escalations */}
      <div className="grid gap-6 lg:grid-cols-[1fr,360px]">
        <section aria-labelledby="stores-heading">
          <div className="mb-3 flex items-end justify-between">
            <h2
              id="stores-heading"
              className="text-xs font-bold uppercase tracking-wide text-drs-gray-light"
            >
              Butikker i distriktet
            </h2>
            <Link
              href="/regional/compare"
              className="text-sm font-semibold text-drs-green-dark hover:underline"
            >
              Sammenlign butikker →
            </Link>
          </div>
          {isLoading ? (
            <div className="h-64 animate-pulse rounded-drs bg-drs-page" />
          ) : data ? (
            <SlaHeatmap rows={data.storeRows} metric="sla" columns={6} />
          ) : null}
        </section>

        <aside aria-labelledby="escalations-heading">
          <h2
            id="escalations-heading"
            className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            Åbne eskaleringer
          </h2>
          {isLoading ? (
            <div className="h-64 animate-pulse rounded-drs bg-drs-page" />
          ) : data?.escalations.length === 0 ? (
            <p className="rounded-drs border border-dashed border-drs-gray-light/60 bg-white p-4 text-sm text-drs-gray">
              Ingen aktive eskaleringer.
            </p>
          ) : (
            <ul className="space-y-2">
              {data?.escalations.map((e) => (
                <EscalationRow key={e.id} item={e} />
              ))}
            </ul>
          )}
        </aside>
      </div>
    </main>
  );
}

/** Row in the right-rail escalations list. Links to the store alarm screen. */
function EscalationRow({ item }: { item: RegionEscalation }) {
  const severityClass =
    item.severity === "P1"
      ? "bg-red-500 text-white"
      : item.severity === "P2"
        ? "bg-[#f47e1f] text-white"
        : "bg-[#f4c83f] text-[#5a4200]";

  return (
    <li>
      <Link
        href={`/store/alarms?storeId=${encodeURIComponent(item.storeId)}`}
        className="block rounded-drs border border-drs-gray-light/30 bg-white p-3 transition-shadow hover:shadow-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
      >
        <div className="flex items-center gap-2">
          <span
            className={`inline-flex items-center rounded-full px-2 py-0.5 text-[10px] font-bold uppercase ${severityClass}`}
          >
            {item.severity}
          </span>
          <span className="truncate text-sm font-semibold text-drs-gray">
            {item.storeName}
          </span>
        </div>
        <p className="mt-1 line-clamp-2 text-xs text-drs-gray-light">{item.summary}</p>
        <p className="mt-1 text-[11px] text-drs-gray-light">
          Åbnet {formatRelativeDay(item.openedAtUtc)} · {formatTime(item.openedAtUtc)}
        </p>
      </Link>
    </li>
  );
}
