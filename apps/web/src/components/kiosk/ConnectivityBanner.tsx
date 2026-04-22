"use client";

import {
  formatOfflineDuration,
  type ConnectivityState,
} from "@/lib/kiosk/connectivity";

/**
 * SCR-111 orange connectivity banner. Renders only when the detector
 * reports `offline`. Shows the time-since-offline counter so staff can
 * gauge whether this is a blip or an actual outage.
 *
 * The banner is intentionally loud — full-width, high-contrast orange
 * stripe with a pulsing dot — because it's meant to be read from across
 * a store by an employee who isn't actively looking at the tablet.
 *
 * @param state Current connectivity state from {@link useConnectivity}.
 * @param now   Wall-clock time from {@link useKioskClock}. Passing the
 *              clock in lets the caller decide the refresh rate (1 s
 *              for the visible counter).
 */
export function ConnectivityBanner({
  state,
  now,
}: {
  state: ConnectivityState;
  now: Date;
}): JSX.Element | null {
  if (state.status !== "offline") return null;

  const duration = formatOfflineDuration(state.offlineSince, now);

  return (
    <div
      role="alert"
      aria-live="assertive"
      className={[
        "flex w-full items-center gap-3",
        "bg-drs-orange px-6 py-3 text-white shadow-md",
      ].join(" ")}
    >
      <span
        aria-hidden="true"
        className="relative flex h-3 w-3"
      >
        <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-white opacity-75" />
        <span className="relative inline-flex h-3 w-3 rounded-full bg-white" />
      </span>
      <div className="flex flex-1 items-baseline justify-between">
        <p className="text-lg font-semibold">
          Ingen forbindelse til Vores Pant
        </p>
        <p className="text-base tabular-nums">
          Offline {duration || "nu"}
        </p>
      </div>
    </div>
  );
}
