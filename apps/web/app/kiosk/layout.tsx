"use client";

import { useEffect } from "react";
import { registerKioskServiceWorker } from "@/lib/kiosk/sw-registration";

/**
 * Layout for `/kiosk/*`. Deliberately minimal:
 *
 *   - No `AppShell` (sidebar + top bar are wrong for a kiosk).
 *   - No `RequireAuth` guard — the kiosk uses device-bound auth held in
 *     `localStorage`, not MSAL. An unauthed kiosk redirects itself to
 *     `/kiosk/[storeId]/activate` from the page component; pushing the
 *     tablet to `/auth/login` would be pointless (there's no staff
 *     member to sign in).
 *   - Registers the scope-limited service worker on mount so the
 *     SCR-111 last-known-state fallback works on the next reload.
 *
 * `AppProviders` (React Query, telemetry, theme) is already applied in
 * `app/layout.tsx`, so children under this subtree still participate
 * in the React Query client and Application Insights without any
 * duplicate wiring.
 */
export default function KioskLayout({
  children,
}: {
  children: React.ReactNode;
}): JSX.Element {
  useEffect(() => {
    void registerKioskServiceWorker();
  }, []);

  return (
    <div className="min-h-screen bg-[#f5f5f3] font-body text-drs-gray">
      {children}
    </div>
  );
}
