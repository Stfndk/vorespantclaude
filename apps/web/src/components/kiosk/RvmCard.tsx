"use client";

import type { KioskRvm } from "@/types/kiosk";

/**
 * SCR-110 RVM tile — one card per reverse vending machine, showing the
 * machine ID, derived health status, box-fill level, and today's
 * accepted-unit count. Status-driven border colour is the primary
 * affordance so the wall of tiles reads as a traffic-light grid.
 *
 * In SCR-111 (offline) mode, the card is greyed — the aged payload
 * shouldn't imply the counter is fresh — but all the numbers stay
 * visible so the store can still see "what we last knew".
 *
 * @param rvm     The RVM record from the kiosk dashboard.
 * @param stale   True when the whole dashboard is rendered from the
 *                last-known-state cache. Dims the card so the stale
 *                pill on the parent header makes visual sense.
 */
export function RvmCard({
  rvm,
  stale = false,
}: {
  rvm: KioskRvm;
  stale?: boolean;
}): JSX.Element {
  const statusStyles: Record<KioskRvm["status"], string> = {
    ok: "border-drs-green-dark bg-drs-green/5",
    warning: "border-drs-yellow bg-drs-yellow/10",
    critical: "border-[#c0392b] bg-[#c0392b]/10",
    offline: "border-drs-gray bg-drs-gray/10",
  };

  const statusDot: Record<KioskRvm["status"], string> = {
    ok: "bg-drs-green-dark",
    warning: "bg-drs-yellow",
    critical: "bg-[#c0392b]",
    offline: "bg-drs-gray",
  };

  // Fill meter — 0-100, styled red past 90 %, amber 75-90 %, else green.
  const fill = Math.max(0, Math.min(100, rvm.fillPercent));
  const fillColour =
    fill >= 90
      ? "bg-[#c0392b]"
      : fill >= 75
        ? "bg-drs-orange"
        : "bg-drs-green-dark";

  return (
    <article
      className={[
        "flex flex-col gap-3 rounded-lg border-2 p-5",
        "transition-opacity",
        statusStyles[rvm.status],
        stale ? "opacity-70" : "",
      ].join(" ")}
      aria-label={`Maskine ${rvm.id}, ${rvm.statusLabel}`}
    >
      <header className="flex items-center justify-between">
        <h3 className="font-display text-xl font-bold text-drs-gray">
          {rvm.id}
        </h3>
        <span className="inline-flex items-center gap-2 text-sm font-medium text-drs-gray">
          <span
            aria-hidden="true"
            className={[
              "inline-block h-2.5 w-2.5 rounded-full",
              statusDot[rvm.status],
            ].join(" ")}
          />
          {rvm.statusLabel}
        </span>
      </header>

      {rvm.note ? (
        <p className="text-sm leading-snug text-drs-gray">{rvm.note}</p>
      ) : null}

      <div className="mt-auto flex items-end justify-between gap-4">
        <div>
          <p className="font-display text-3xl font-bold tabular-nums text-drs-gray">
            {rvm.unitsToday.toLocaleString("da-DK")}
          </p>
          <p className="text-xs uppercase tracking-wide text-drs-gray/70">
            Enheder i dag
          </p>
        </div>

        <div className="w-28">
          <p className="text-xs uppercase tracking-wide text-drs-gray/70">
            Boks {rvm.binLabel}
          </p>
          <div className="mt-1 h-2 overflow-hidden rounded-full bg-drs-gray-light/50">
            <div
              className={`h-full ${fillColour}`}
              style={{ width: `${fill}%` }}
              aria-hidden="true"
            />
          </div>
          <p className="mt-1 text-right text-xs tabular-nums text-drs-gray">
            {fill.toFixed(0)} %
          </p>
        </div>
      </div>

      {typeof rvm.uptimePercent === "number" ? (
        <p className="text-xs text-drs-gray/70">
          Oppetid {rvm.uptimePercent.toFixed(1)} %
        </p>
      ) : null}
    </article>
  );
}
