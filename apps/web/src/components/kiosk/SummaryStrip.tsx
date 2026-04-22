"use client";

import type { KioskSummary } from "@/types/kiosk";

/**
 * SCR-110 bottom strip with today's totals at a glance — total units,
 * pantværdi (deposit DKK), open cases, and 24 h uptime. Four big
 * numbers spaced across the full width; the tile is the last thing the
 * eye lands on when scanning the dashboard.
 */
export function SummaryStrip({
  summary,
}: {
  summary: KioskSummary;
}): JSX.Element {
  const depositDkk = summary.depositDkk.toLocaleString("da-DK", {
    minimumFractionDigits: 0,
    maximumFractionDigits: 0,
  });

  const uptime = summary.uptimeDayPercent;
  const uptimeTone = uptime >= 98 ? "good" : "warn";
  const casesTone = summary.openCases === 0 ? "default" : "warn";

  return (
    <section
      aria-label="Dagens tal"
      className="grid gap-4 rounded-lg border border-drs-gray-light bg-white p-5 md:grid-cols-4"
    >
      <Stat
        label="Enheder i dag"
        value={summary.unitsToday.toLocaleString("da-DK")}
      />
      <Stat label="Pantværdi" value={`${depositDkk} kr.`} />
      <Stat
        label="Åbne sager"
        value={summary.openCases.toString()}
        tone={casesTone}
      />
      <Stat
        label="Oppetid 24 t"
        value={`${uptime.toFixed(1)} %`}
        tone={uptimeTone}
      />
    </section>
  );
}

function Stat({
  label,
  value,
  tone = "default",
}: {
  label: string;
  value: string;
  tone?: "default" | "good" | "warn";
}): JSX.Element {
  const toneColour = {
    default: "text-drs-gray",
    good: "text-drs-green-dark",
    warn: "text-drs-orange",
  }[tone];

  return (
    <div>
      <p className="text-sm uppercase tracking-wide text-drs-gray/70">
        {label}
      </p>
      <p
        className={[
          "mt-1 font-display text-3xl font-bold tabular-nums",
          toneColour,
        ].join(" ")}
      >
        {value}
      </p>
    </div>
  );
}
