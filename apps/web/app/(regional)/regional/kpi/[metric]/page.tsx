"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useKpiTrend } from "@/hooks/use-kpi";
import { RangeSelector } from "@/components/regional/range-selector";
import { Sparkline } from "@/components/regional/sparkline";
import {
  formatDeltaLabel,
  formatKpiValue,
} from "@/lib/regional/kpi-format";
import type { KpiIncidentRow, KpiMetricId, KpiRange } from "@/types/kpi";
import { formatRelativeDay, formatTime } from "@/lib/store/date-danish";

/**
 * SCR-041 — Metric trend drilldown.
 *
 * The "what happened and why" page for a single KPI. Layout:
 *
 *   1. Breadcrumb back to the dashboard.
 *   2. Hero stat — the period average, delta vs. previous period, target.
 *   3. Aux tiles — up to 3 supporting numbers (min, max, target-hit-rate).
 *   4. Big chart — current period + previous period overlay as a sparkline
 *      pair. We reuse the sparkline component and layer two SVGs — a dashed
 *      stroke for the previous period, solid for the current.
 *   5. Incidents table — any P1/P2/P3 alarms that occurred in the range,
 *      with durations, to explain dips.
 */
export default function KpiTrendPage() {
  const params = useParams<{ metric: string }>();
  const storeId = useActiveContext((s) => s.activeStoreId);
  const [range, setRange] = useState<KpiRange>("12w");

  const metric = params?.metric ?? null;
  const { data, isLoading, isError } = useKpiTrend({ storeId, metric, range });

  return (
    <main className="mx-auto max-w-6xl space-y-6 px-6 py-8 md:px-8">
      <nav aria-label="Brødkrumme" className="text-xs text-drs-gray-light">
        <Link href="/regional/kpi" className="hover:underline">
          KPI'er
        </Link>
        <span className="mx-1">/</span>
        <span className="text-drs-gray">{data?.label ?? metric}</span>
      </nav>

      <header className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            {data?.label ?? "Metric"}
          </h1>
          {data?.storeName && (
            <p className="mt-1 text-sm text-drs-gray-light">{data.storeName}</p>
          )}
        </div>
        <RangeSelector value={range} onChange={setRange} />
      </header>

      {isError && (
        <div className="rounded-drs border border-red-300 bg-red-50 p-4 text-sm text-red-700">
          Kunne ikke hente trend-data for metrikken.
        </div>
      )}

      {/* Hero */}
      {isLoading ? (
        <div className="h-32 animate-pulse rounded-drs bg-drs-page" />
      ) : data ? (
        <section
          aria-label="Hovednøgletal"
          className="rounded-drs border border-drs-gray-light/30 bg-white p-5"
        >
          <div className="flex flex-wrap items-baseline gap-4">
            <span className="font-display text-5xl font-bold tabular-nums text-drs-gray">
              {formatKpiValue(data.averageValue, metricKind(data.metric))}
            </span>
            {data.unit && (
              <span className="text-lg text-drs-gray-light">{data.unit}</span>
            )}
            <span
              className={`text-sm font-bold ${
                data.direction === "up"
                  ? "text-drs-green-dark"
                  : data.direction === "down"
                    ? "text-red-600"
                    : "text-drs-gray-light"
              }`}
            >
              {formatDeltaLabel(data.deltaPercent)} vs. forrige periode
            </span>
            {data.target !== null && (
              <span className="text-sm text-drs-gray-light">
                Mål: {formatKpiValue(data.target, metricKind(data.metric))}
                {data.unit}
              </span>
            )}
          </div>
        </section>
      ) : null}

      {/* Aux tiles */}
      {data && data.aux.length > 0 && (
        <section
          aria-label="Supplerende nøgletal"
          className="grid grid-cols-2 gap-3 md:grid-cols-3"
        >
          {data.aux.map((a) => (
            <div
              key={a.label}
              className="rounded-drs border border-drs-gray-light/30 bg-white p-3"
            >
              <div className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
                {a.label}
              </div>
              <div className="mt-1 font-display text-xl font-bold tabular-nums text-drs-gray">
                {a.value}
              </div>
            </div>
          ))}
        </section>
      )}

      {/* Chart */}
      <section aria-labelledby="chart-heading">
        <h2
          id="chart-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Udvikling
        </h2>
        {isLoading ? (
          <div className="h-60 animate-pulse rounded-drs bg-drs-page" />
        ) : data ? (
          <div className="rounded-drs border border-drs-gray-light/30 bg-white p-4">
            <div style={{ position: "relative", height: 220 }}>
              {/* Previous period (ghost) */}
              {data.previousSeries.length > 0 && (
                <div
                  aria-hidden="true"
                  style={{ position: "absolute", inset: 0, opacity: 0.35 }}
                >
                  <Sparkline
                    points={data.previousSeries}
                    width={720}
                    height={220}
                    stroke="var(--drs-gray-light, #b0b0b0)"
                    strokeWidth={2}
                  />
                </div>
              )}
              {/* Current period */}
              <div style={{ position: "absolute", inset: 0 }}>
                <Sparkline
                  points={data.series}
                  width={720}
                  height={220}
                  stroke="var(--drs-green, #93c24c)"
                  fill="var(--drs-green, #93c24c)"
                  fillOpacity={0.2}
                  strokeWidth={2}
                  label={`${data.label} — ${data.range}`}
                />
              </div>
            </div>
            <div className="mt-2 flex flex-wrap gap-4 text-[11px] text-drs-gray-light">
              <span className="inline-flex items-center gap-1">
                <span className="inline-block h-2 w-4 rounded-sm bg-drs-green" />
                Aktuel periode
              </span>
              {data.previousSeries.length > 0 && (
                <span className="inline-flex items-center gap-1">
                  <span className="inline-block h-2 w-4 rounded-sm bg-drs-gray-light opacity-60" />
                  Forrige periode
                </span>
              )}
            </div>
          </div>
        ) : null}
      </section>

      {/* Incidents */}
      <section aria-labelledby="incidents-heading">
        <h2
          id="incidents-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Hændelser i perioden
        </h2>
        {data?.incidents.length === 0 ? (
          <p className="rounded-drs border border-dashed border-drs-gray-light/60 bg-white p-4 text-sm text-drs-gray">
            Ingen hændelser logget i denne periode.
          </p>
        ) : (
          <div className="overflow-x-auto rounded-drs border border-drs-gray-light/30 bg-white">
            <table className="min-w-full text-sm">
              <thead className="bg-drs-page text-left text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
                <tr>
                  <th scope="col" className="px-3 py-2">Tidspunkt</th>
                  <th scope="col" className="px-3 py-2">Sværhedsgrad</th>
                  <th scope="col" className="px-3 py-2">RVM</th>
                  <th scope="col" className="px-3 py-2">Varighed</th>
                  <th scope="col" className="px-3 py-2">Beskrivelse</th>
                </tr>
              </thead>
              <tbody>
                {data?.incidents.map((i) => <IncidentRow key={i.id} row={i} />)}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </main>
  );
}

/** Map metric id → formatter kind for the hero value. */
function metricKind(m: KpiMetricId): "percent" | "count" | "minutes" | "raw" {
  switch (m) {
    case "uptime":
    case "sla-compliance":
    case "container-fill":
      return "percent";
    case "units-collected":
    case "open-cases":
    case "reset-count":
      return "count";
    default:
      return "raw";
  }
}

function IncidentRow({ row }: { row: KpiIncidentRow }) {
  const severityClass =
    row.severity === "P1"
      ? "bg-red-500 text-white"
      : row.severity === "P2"
        ? "bg-[#f47e1f] text-white"
        : "bg-[#f4c83f] text-[#5a4200]";

  const duration =
    row.durationMinutes === null
      ? "Åben"
      : row.durationMinutes < 60
        ? `${row.durationMinutes} min`
        : `${Math.floor(row.durationMinutes / 60)}t ${row.durationMinutes % 60}m`;

  return (
    <tr className="border-t border-drs-gray-light/20">
      <td className="whitespace-nowrap px-3 py-2 text-drs-gray">
        {formatRelativeDay(row.startedAtUtc)} · {formatTime(row.startedAtUtc)}
      </td>
      <td className="px-3 py-2">
        <span
          className={`inline-flex items-center rounded-full px-2 py-0.5 text-[10px] font-bold uppercase ${severityClass}`}
        >
          {row.severity}
        </span>
      </td>
      <td className="px-3 py-2 text-drs-gray">{row.rvmId ?? "—"}</td>
      <td className="px-3 py-2 text-drs-gray">{duration}</td>
      <td className="px-3 py-2 text-drs-gray-light">{row.summary}</td>
    </tr>
  );
}
