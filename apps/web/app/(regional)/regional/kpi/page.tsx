"use client";

import Link from "next/link";
import { useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useKpiDashboard } from "@/hooks/use-kpi";
import { KpiCard } from "@/components/regional/kpi-card";
import { RangeSelector } from "@/components/regional/range-selector";
import { Sparkline } from "@/components/regional/sparkline";
import { formatDecimalDanish } from "@/lib/regional/kpi-format";
import type { KpiDataPoint, KpiInsight, KpiRange } from "@/types/kpi";

/**
 * SCR-040 — Store KPI dashboard.
 *
 * Four layout blocks:
 *
 *   1. Header — store name, range selector.
 *   2. KPI grid — up to 6 drillable cards (Uptime, SLA, Units, Open cases,
 *      Container fill, Reset count). Each card is a `<Link>` to
 *      `/regional/kpi/[metric]`.
 *   3. Daily collection — full-width bar chart rendered as plain SVG rects
 *      (no chart lib dependency; keeps the page lean for the <1s TTI target).
 *   4. Insights rail — pre-localised narrative strings from the backend.
 */
export default function KpiDashboardPage() {
  const storeId = useActiveContext((s) => s.activeStoreId);
  const [range, setRange] = useState<KpiRange>("4w");
  const { data, isLoading, isError } = useKpiDashboard(storeId, range);

  if (!storeId) {
    return (
      <main className="mx-auto max-w-6xl px-6 py-8">
        <h1 className="font-display text-2xl text-drs-green-dark">KPI'er</h1>
        <p className="mt-4 rounded-drs border border-dashed border-drs-gray-light bg-white p-6 text-drs-gray">
          Vælg en butik i toppen af siden for at se KPI-dashboardet.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-6xl space-y-8 px-6 py-8 md:px-8">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            KPI'er{data?.storeName ? ` — ${data.storeName}` : ""}
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Nøgletal for den valgte periode. Klik på et kort for detaljer.
          </p>
        </div>
        <RangeSelector value={range} onChange={setRange} />
      </header>

      {isError && (
        <div className="rounded-drs border border-red-300 bg-red-50 p-4 text-sm text-red-700">
          Kunne ikke hente KPI-data for butikken.
        </div>
      )}

      {/* KPI grid */}
      <section aria-labelledby="cards-heading">
        <h2 id="cards-heading" className="sr-only">
          Nøgletal
        </h2>
        {isLoading ? (
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
            {Array.from({ length: 6 }).map((_, i) => (
              <div key={i} className="h-40 animate-pulse rounded-drs bg-drs-page" />
            ))}
          </div>
        ) : data ? (
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
            {data.cards.map((card) => (
              <KpiCard
                key={card.metric}
                card={card}
                href={`/regional/kpi/${encodeURIComponent(card.metric)}`}
              />
            ))}
          </div>
        ) : null}
      </section>

      {/* Daily collection + insights */}
      <div className="grid gap-6 lg:grid-cols-[1fr,340px]">
        <section aria-labelledby="daily-heading">
          <h2
            id="daily-heading"
            className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            Daglig indsamling
          </h2>
          {isLoading ? (
            <div className="h-48 animate-pulse rounded-drs bg-drs-page" />
          ) : data ? (
            <DailyCollectionChart points={data.dailyCollection} />
          ) : null}
        </section>

        <aside aria-labelledby="insights-heading">
          <h2
            id="insights-heading"
            className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            Indsigter
          </h2>
          {isLoading ? (
            <div className="h-48 animate-pulse rounded-drs bg-drs-page" />
          ) : data?.insights.length === 0 ? (
            <p className="rounded-drs border border-dashed border-drs-gray-light/60 bg-white p-4 text-sm text-drs-gray">
              Ingen bemærkelsesværdige ændringer i perioden.
            </p>
          ) : (
            <ul className="space-y-2">
              {data?.insights.map((insight) => (
                <InsightRow key={insight.id} insight={insight} />
              ))}
            </ul>
          )}
        </aside>
      </div>
    </main>
  );
}

/**
 * Pure-SVG vertical bar chart. Stateless, no lib — renders one rect per
 * bucket scaled to the max value in the series. Uses the same sparkline
 * colour palette for visual consistency with the KPI cards.
 */
function DailyCollectionChart({ points }: { points: readonly KpiDataPoint[] }) {
  if (points.length === 0) {
    return (
      <div className="rounded-drs border border-dashed border-drs-gray-light/60 bg-white p-6 text-center text-sm text-drs-gray">
        Ingen data for perioden.
      </div>
    );
  }
  const max = Math.max(...points.map((p) => p.value), 1);
  const width = 720;
  const height = 180;
  const padX = 24;
  const padY = 24;
  const barW = Math.max(2, (width - padX * 2) / points.length - 2);

  return (
    <div className="rounded-drs border border-drs-gray-light/30 bg-white p-4">
      <svg
        viewBox={`0 0 ${width} ${height}`}
        preserveAspectRatio="none"
        role="img"
        aria-label={`Daglig indsamling — ${points.length} dage, max ${formatDecimalDanish(max)}`}
        style={{ width: "100%", height: "180px" }}
      >
        {/* Axis baseline */}
        <line
          x1={padX}
          y1={height - padY}
          x2={width - padX}
          y2={height - padY}
          stroke="#cfcfcf"
          strokeWidth="1"
        />
        {points.map((p, i) => {
          const h = ((height - padY * 2) * p.value) / max;
          const x = padX + i * ((width - padX * 2) / points.length);
          const y = height - padY - h;
          return (
            <rect
              key={p.bucketStartUtc}
              x={x}
              y={y}
              width={barW}
              height={h}
              fill="var(--drs-green, #93c24c)"
              rx={2}
            />
          );
        })}
      </svg>
      <div className="mt-1 flex items-center justify-between text-[11px] text-drs-gray-light">
        <span>{new Date(points[0].bucketStartUtc).toLocaleDateString("da-DK")}</span>
        <span>{new Date(points[points.length - 1].bucketStartUtc).toLocaleDateString("da-DK")}</span>
      </div>
    </div>
  );
}

/** One insight bullet — colour coded by severity. */
function InsightRow({ insight }: { insight: KpiInsight }) {
  const severityClass =
    insight.severity === "good"
      ? "border-drs-green/40 bg-drs-green/10 text-drs-green-dark"
      : insight.severity === "warn"
        ? "border-[#f4c83f]/60 bg-[#fdeddd] text-[#f47e1f]"
        : "border-drs-blue/30 bg-drs-blue/10 text-drs-blue";

  // We support **bold** markers in the pre-localised text so the backend can
  // emphasise key numbers without us having to re-parse Danish sentences.
  const parts = insight.text.split(/\*\*(.+?)\*\*/g);

  return (
    <li className={`rounded-drs border p-3 ${severityClass}`}>
      <p className="text-sm">
        {parts.map((part, i) =>
          i % 2 === 1 ? (
            <strong key={i} className="font-bold">
              {part}
            </strong>
          ) : (
            <span key={i}>{part}</span>
          ),
        )}
      </p>
    </li>
  );
}
