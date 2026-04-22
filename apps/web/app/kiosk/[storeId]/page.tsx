"use client";

import { useEffect, useMemo } from "react";
import { useRouter } from "next/navigation";
import { useConnectivity, useKioskClock, useKioskDashboard } from "@/hooks/use-kiosk";
import { readKioskToken, isKioskTokenExpired } from "@/lib/kiosk/kiosk-auth";
import { ConnectivityBanner } from "@/components/kiosk/ConnectivityBanner";
import { KioskHeader } from "@/components/kiosk/KioskHeader";
import { RvmCard } from "@/components/kiosk/RvmCard";
import { StalePill } from "@/components/kiosk/StalePill";
import { NextPickupCard } from "@/components/kiosk/NextPickupCard";
import { AlertCard } from "@/components/kiosk/AlertCard";
import { MessageCard } from "@/components/kiosk/MessageCard";
import { SummaryStrip } from "@/components/kiosk/SummaryStrip";
import { HelpCard } from "@/components/kiosk/HelpCard";
import { PinLock } from "@/components/kiosk/PinLock";

/**
 * Kiosk dashboard — SCR-110 (live) switching to SCR-111 (offline) based
 * on the connectivity detector. Composes the kiosk building blocks:
 *
 *   - Header bar (DRS gradient, store name, live clock)
 *   - Connectivity banner (hidden when online)
 *   - RVM tile grid (opacity-dimmed when stale)
 *   - Next-pickup + alerts + messages side-panel
 *   - Totals strip along the bottom
 *   - Help card when offline
 *   - PIN lock anchored in the corner
 *
 * The page never spins — `placeholderData` in the React Query hook
 * hydrates from the last-known-state cache on cold mount, so there's
 * always something on screen even before the first fetch completes.
 *
 * Unauth flow: if there's no device token (first boot) or the token is
 * expired, the page redirects to `/kiosk/[storeId]/activate` where the
 * technician enters the one-time activation code.
 */
export default function KioskPage({
  params,
}: {
  params: { storeId: string };
}): JSX.Element {
  const router = useRouter();
  const now = useKioskClock();
  const connectivity = useConnectivity();
  const { data, error } = useKioskDashboard(params.storeId);

  // Redirect to activation on first boot or token expiry. Runs only on
  // the client because tokens live in localStorage.
  useEffect(() => {
    const token = readKioskToken();
    if (!token || isKioskTokenExpired(token) || token.storeId !== params.storeId) {
      router.replace(`/kiosk/${params.storeId}/activate`);
    }
  }, [params.storeId, router]);

  const isOffline = connectivity.status === "offline";
  const isStale = isOffline && Boolean(data);

  // We sort RVMs with broken ones first so the operator's eye lands on
  // problems — useMemo because the dashboard ticks every 30 s and we
  // don't want to re-sort on unrelated re-renders (clock tick etc).
  const sortedRvms = useMemo(() => {
    if (!data) return [];
    const order: Record<string, number> = {
      critical: 0,
      warning: 1,
      offline: 2,
      ok: 3,
    };
    return [...data.rvms].sort(
      (a, b) => (order[a.status] ?? 9) - (order[b.status] ?? 9),
    );
  }, [data]);

  return (
    <main className="relative flex min-h-screen flex-col">
      <KioskHeader
        storeName={data?.storeName ?? "Vores Pant"}
        storeSubtitle={data?.storeSubtitle}
        now={now}
      />

      <ConnectivityBanner state={connectivity} now={now} />

      <section className="flex-1 px-8 py-6">
        {!data && !error ? (
          <p className="text-drs-gray/70">Henter butikkens status…</p>
        ) : null}

        {data ? (
          <div className="grid gap-6 lg:grid-cols-3">
            {/* Main column — RVM tiles */}
            <div className="lg:col-span-2">
              <header className="mb-4 flex items-baseline justify-between">
                <h2 className="font-display text-2xl font-bold text-drs-gray">
                  Pantmaskiner
                </h2>
                {isStale ? (
                  <StalePill generatedUtc={data.generatedUtc} now={now} />
                ) : null}
              </header>
              <div className="grid gap-4 sm:grid-cols-2">
                {sortedRvms.map((rvm) => (
                  <RvmCard key={rvm.machineId} rvm={rvm} stale={isStale} />
                ))}
              </div>
            </div>

            {/* Side column — pickups / alerts / messages / help */}
            <aside className="flex flex-col gap-4">
              <NextPickupCard pickup={data.nextPickup} />
              <AlertCard alerts={data.alerts} />
              <MessageCard messages={data.messages} />
              {isOffline ? <HelpCard /> : null}
            </aside>
          </div>
        ) : null}

        {data ? (
          <div className="mt-6">
            <SummaryStrip summary={data.summary} />
          </div>
        ) : null}

        {!data && error ? (
          <div className="mt-6">
            <HelpCard />
          </div>
        ) : null}
      </section>

      <PinLock
        onUnlock={() => router.replace(`/kiosk/${params.storeId}/activate`)}
      />
    </main>
  );
}
