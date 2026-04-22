"use client";

import type { KioskAlert } from "@/types/kiosk";

/**
 * SCR-110 "Åbne alarmer" card — renders the list of active RVM / store
 * alarms. Each item carries a severity chip (P1/P2/P3) plus an SLA
 * countdown so staff can tell "need to fix now" from "someone else has
 * time".
 *
 * @param alerts  The alert list from the dashboard payload. Pass an
 *                empty array to render the "no alarms" state.
 */
export function AlertCard({
  alerts,
}: {
  alerts: KioskAlert[];
}): JSX.Element {
  const severityStyles: Record<KioskAlert["severity"], string> = {
    P1: "bg-[#c0392b]/15 text-[#c0392b] ring-[#c0392b]/40",
    P2: "bg-drs-orange/15 text-drs-orange ring-drs-orange/40",
    P3: "bg-drs-yellow/20 text-drs-gray ring-drs-yellow/50",
  };

  return (
    <article className="rounded-lg border border-drs-gray-light bg-white p-5">
      <header className="flex items-baseline justify-between">
        <h3 className="font-display text-xl font-bold text-drs-gray">
          Åbne alarmer
        </h3>
        <span className="text-sm text-drs-gray/70">
          {alerts.length === 0
            ? "Ingen aktive"
            : `${alerts.length} aktiv${alerts.length === 1 ? "" : "e"}`}
        </span>
      </header>

      {alerts.length === 0 ? (
        <p className="mt-3 text-sm text-drs-gray/70">
          Alt kører som det skal.
        </p>
      ) : (
        <ul className="mt-3 flex flex-col gap-3">
          {alerts.map((a) => {
            const opened = new Intl.DateTimeFormat("da-DK", {
              timeZone: "Europe/Copenhagen",
              hour: "2-digit",
              minute: "2-digit",
            }).format(new Date(a.openedUtc));

            const sla = formatSla(a.slaMinutesRemaining);

            return (
              <li
                key={a.id}
                className="flex items-start gap-3 border-t border-drs-gray-light/60 pt-3 first:border-t-0 first:pt-0"
              >
                <span
                  className={[
                    "inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-bold ring-1",
                    severityStyles[a.severity],
                  ].join(" ")}
                >
                  {a.severity}
                </span>
                <div className="min-w-0 flex-1">
                  <p className="font-medium text-drs-gray">{a.title}</p>
                  {a.detail ? (
                    <p className="mt-0.5 text-sm text-drs-gray/80">
                      {a.detail}
                    </p>
                  ) : null}
                  <p className="mt-0.5 text-xs text-drs-gray/70">
                    {a.rvmId ? `${a.rvmId} · ` : ""}Åbnet {opened}
                    {sla ? ` · ${sla}` : ""}
                  </p>
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </article>
  );
}

/**
 * Render the SLA countdown as a short Danish phrase. Negative values
 * mean the SLA has already lapsed — surfaced as "SLA overskredet" so
 * staff know this is past the response window.
 */
function formatSla(minutes: number | null): string | null {
  if (minutes === null || !Number.isFinite(minutes)) return null;
  if (minutes < 0) return "SLA overskredet";
  if (minutes < 60) return `SLA ${minutes} min`;
  const hours = Math.floor(minutes / 60);
  const rem = minutes % 60;
  return rem === 0 ? `SLA ${hours} t` : `SLA ${hours} t ${rem} min`;
}
