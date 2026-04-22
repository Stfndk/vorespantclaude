"use client";

import { Toaster as SonnerToaster } from "sonner";

/**
 * Global toast host. Mounted once per app shell — Sonner keeps its own queue,
 * so any component that imports `toast` from `sonner` can fire a toast and it
 * lands here.
 *
 * Styling notes:
 *   - Matches DRS tokens (green success, orange warning, error red) via the
 *     `toastOptions.classNames` map.
 *   - Positioned bottom-right on desktop, bottom-centre on mobile — Sonner's
 *     default `bottom-right` already collapses to full-width on small screens.
 *   - `richColors` is off because we override colours explicitly; the default
 *     palette clashes with DRS green.
 *
 * @remarks
 * Sonner renders via a portal, so it must be a client component and live
 * somewhere inside the provider tree. Mounting it inside `AppShell` means
 * toasts only fire on authenticated surfaces — which is what we want.
 */
export function Toaster() {
  return (
    <SonnerToaster
      position="bottom-right"
      duration={5000}
      closeButton
      toastOptions={{
        classNames: {
          toast:
            "rounded-drs border border-drs-gray-light/50 bg-white text-drs-gray shadow-lg",
          title: "font-medium",
          description: "text-sm text-drs-gray",
          success: "border-drs-green text-drs-green-dark",
          error: "border-[#c0392b] text-[#c0392b]",
          warning: "border-drs-orange text-drs-orange",
          info: "border-drs-blue text-drs-blue",
        },
      }}
    />
  );
}
