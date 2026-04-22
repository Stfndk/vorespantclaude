"use client";

/**
 * SCR-110 kiosk header — the DRS green gradient bar that sits above the
 * main dashboard. Shows the store name, city, and a live wall clock so
 * staff can confirm the display is live.
 *
 * Kept as a pure presentational component — the clock is passed in so
 * the same 1 s tick drives the connectivity banner counter.
 */
export function KioskHeader({
  storeName,
  storeSubtitle,
  now,
}: {
  storeName: string;
  storeSubtitle?: string | null;
  now: Date;
}): JSX.Element {
  const time = new Intl.DateTimeFormat("da-DK", {
    timeZone: "Europe/Copenhagen",
    hour: "2-digit",
    minute: "2-digit",
  }).format(now);

  const date = new Intl.DateTimeFormat("da-DK", {
    timeZone: "Europe/Copenhagen",
    weekday: "long",
    day: "2-digit",
    month: "long",
  }).format(now);

  return (
    <header
      className={[
        "flex items-center justify-between gap-6 px-8 py-6",
        "bg-gradient-to-r from-drs-green-dark via-drs-green to-drs-green-dark",
        "text-white",
      ].join(" ")}
    >
      <div className="min-w-0">
        <p className="text-sm uppercase tracking-widest text-white/70">
          Vores Pant · Butikskiosk
        </p>
        <h1 className="font-display text-3xl font-bold leading-tight">
          {storeName}
        </h1>
        {storeSubtitle ? (
          <p className="mt-1 text-base text-white/80">{storeSubtitle}</p>
        ) : null}
      </div>
      <div className="shrink-0 text-right">
        <p className="font-display text-4xl font-bold leading-none tabular-nums">
          {time}
        </p>
        <p className="mt-1 text-sm capitalize text-white/80">{date}</p>
      </div>
    </header>
  );
}
