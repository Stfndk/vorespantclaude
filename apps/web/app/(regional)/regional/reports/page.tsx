"use client";

import Link from "next/link";
import { useSavedReports } from "@/hooks/use-reports";
import type { SavedReportSummary } from "@/types/reports";

/**
 * SCR-080 — Reports landing.
 *
 * Two blocks:
 *
 *   1. Hero banner — call-to-action tile linking to the builder
 *      (`/regional/reports/builder`).
 *   2. Saved reports grid — the user's own + shared reports, grouped by
 *      category. Each tile links to the builder opened on that definition.
 */
export default function ReportsLandingPage() {
  const { data, isLoading, isError } = useSavedReports();

  const grouped = (data ?? []).reduce<Record<string, SavedReportSummary[]>>(
    (acc, r) => {
      (acc[r.category] = acc[r.category] ?? []).push(r);
      return acc;
    },
    {},
  );
  const categories = Object.keys(grouped).sort((a, b) => a.localeCompare(b, "da-DK"));

  return (
    <main className="mx-auto max-w-6xl space-y-8 px-6 py-8 md:px-8">
      <header>
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">
          Rapporter
        </h1>
        <p className="mt-1 text-sm text-drs-gray-light">
          Byg og eksporter rapporter — CSV, Excel eller PDF.
        </p>
      </header>

      {/* Hero banner */}
      <section
        aria-labelledby="hero-heading"
        className="flex flex-wrap items-center justify-between gap-4 rounded-drs bg-[linear-gradient(135deg,_var(--drs-green,_#93c24c)_0%,_var(--drs-green-dark,_#2b6b32)_100%)] p-6 text-white"
      >
        <div>
          <h2 id="hero-heading" className="font-display text-xl font-bold">
            Byg en ny rapport
          </h2>
          <p className="mt-1 max-w-xl text-sm opacity-90">
            Vælg datakilde, kolonner og filtre — og se resultatet live, før du
            eksporterer det til CSV, Excel eller PDF.
          </p>
        </div>
        <Link
          href="/regional/reports/builder"
          className="rounded-drs bg-white px-4 py-2 text-sm font-bold text-drs-green-dark shadow-sm transition-shadow hover:shadow-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-white"
        >
          Åbn byggeren →
        </Link>
      </section>

      {/* Saved reports grid */}
      <section aria-labelledby="saved-heading">
        <h2
          id="saved-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Gemte rapporter
        </h2>

        {isLoading ? (
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2 lg:grid-cols-3">
            {Array.from({ length: 6 }).map((_, i) => (
              <div key={i} className="h-32 animate-pulse rounded-drs bg-drs-page" />
            ))}
          </div>
        ) : isError ? (
          <p className="rounded-drs border border-red-300 bg-red-50 p-4 text-sm text-red-700">
            Kunne ikke hente gemte rapporter.
          </p>
        ) : categories.length === 0 ? (
          <p className="rounded-drs border border-dashed border-drs-gray-light/60 bg-white p-6 text-sm text-drs-gray">
            Du har endnu ingen gemte rapporter. Åbn byggeren for at oprette din
            første.
          </p>
        ) : (
          <div className="space-y-6">
            {categories.map((cat) => (
              <div key={cat}>
                <h3 className="mb-2 text-sm font-bold text-drs-gray">{cat}</h3>
                <div className="grid grid-cols-1 gap-3 md:grid-cols-2 lg:grid-cols-3">
                  {grouped[cat].map((r) => <ReportTile key={r.id} report={r} />)}
                </div>
              </div>
            ))}
          </div>
        )}
      </section>
    </main>
  );
}

/** Coloured tile variants map to the five icons used on the design. */
const ICON_CLASS: Record<SavedReportSummary["icon"], string> = {
  green: "bg-drs-green/20 text-drs-green-dark",
  blue: "bg-drs-blue/20 text-drs-blue",
  orange: "bg-[#fdeddd] text-[#f47e1f]",
  navy: "bg-drs-navy/20 text-drs-navy",
  purple: "bg-drs-purple/20 text-drs-purple",
};

function ReportTile({ report }: { report: SavedReportSummary }) {
  return (
    <Link
      href={`/regional/reports/builder?id=${encodeURIComponent(report.id)}`}
      className="group flex gap-3 rounded-drs border border-drs-gray-light/30 bg-white p-4 transition-shadow hover:shadow-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
    >
      <div
        className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-drs font-display text-lg font-bold ${ICON_CLASS[report.icon]}`}
        aria-hidden="true"
      >
        ≣
      </div>
      <div className="min-w-0 flex-1">
        <h3 className="truncate font-bold text-drs-gray group-hover:text-drs-green-dark">
          {report.title}
        </h3>
        {report.description && (
          <p className="mt-0.5 line-clamp-2 text-xs text-drs-gray-light">
            {report.description}
          </p>
        )}
        <p className="mt-2 text-[11px] text-drs-gray-light">
          {report.lastRunUtc
            ? `Senest kørt: ${new Date(report.lastRunUtc).toLocaleDateString("da-DK")}`
            : "Aldrig kørt"}
        </p>
      </div>
    </Link>
  );
}
