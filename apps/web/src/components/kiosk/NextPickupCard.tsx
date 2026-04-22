"use client";

import type { KioskNextPickup } from "@/types/kiosk";

/**
 * SCR-110 "Næste afhentning" card. Shows the next DRS pickup slot,
 * driver identity, an optional ETA narrative, and the estimated load
 * (unit count + box count). Staff use this to line up bottle-banks and
 * clear aisles before the truck arrives.
 */
export function NextPickupCard({
  pickup,
}: {
  pickup: KioskNextPickup | null;
}): JSX.Element {
  if (!pickup) {
    return (
      <article className="rounded-lg border border-drs-gray-light bg-white p-5">
        <h3 className="font-display text-xl font-bold text-drs-gray">
          Næste afhentning
        </h3>
        <p className="mt-2 text-sm text-drs-gray/70">
          Ingen planlagt afhentning.
        </p>
      </article>
    );
  }

  const when = new Intl.DateTimeFormat("da-DK", {
    timeZone: "Europe/Copenhagen",
    weekday: "long",
    day: "2-digit",
    month: "long",
    hour: "2-digit",
    minute: "2-digit",
  }).format(new Date(pickup.scheduledUtc));

  return (
    <article className="rounded-lg border border-drs-gray-light bg-white p-5">
      <h3 className="font-display text-xl font-bold text-drs-gray">
        Næste afhentning
      </h3>
      <p className="mt-2 font-display text-2xl font-bold capitalize text-drs-green-dark">
        {when}
      </p>
      {pickup.etaText ? (
        <p className="mt-1 text-sm text-drs-gray/80">{pickup.etaText}</p>
      ) : null}

      {pickup.driverName || pickup.driverInitials ? (
        <div className="mt-3 flex items-center gap-3">
          {pickup.driverInitials ? (
            <span
              aria-hidden="true"
              className="inline-flex h-9 w-9 items-center justify-center rounded-full bg-drs-blue/10 text-sm font-bold text-drs-blue"
            >
              {pickup.driverInitials}
            </span>
          ) : null}
          <p className="text-sm text-drs-gray">
            {pickup.driverName ?? "Chauffør ikke tildelt"}
          </p>
        </div>
      ) : null}

      {(pickup.estimatedUnits !== null && pickup.estimatedUnits !== undefined) ||
      (pickup.boxCount !== null && pickup.boxCount !== undefined) ? (
        <dl className="mt-4 grid grid-cols-2 gap-3 border-t border-drs-gray-light/60 pt-3 text-sm">
          {typeof pickup.estimatedUnits === "number" ? (
            <div>
              <dt className="text-xs uppercase tracking-wide text-drs-gray/70">
                Estimerede enheder
              </dt>
              <dd className="mt-0.5 font-display text-lg font-bold tabular-nums text-drs-gray">
                {pickup.estimatedUnits.toLocaleString("da-DK")}
              </dd>
            </div>
          ) : null}
          {typeof pickup.boxCount === "number" ? (
            <div>
              <dt className="text-xs uppercase tracking-wide text-drs-gray/70">
                Bokse
              </dt>
              <dd className="mt-0.5 font-display text-lg font-bold tabular-nums text-drs-gray">
                {pickup.boxCount}
              </dd>
            </div>
          ) : null}
        </dl>
      ) : null}
    </article>
  );
}
