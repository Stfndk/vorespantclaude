"use client";

import Link from "next/link";
import { useActiveContext } from "@/stores/active-context";
import { useUpcomingVisits } from "@/hooks/use-visits";
import { StatusPill } from "@/components/store/status-pill";
import {
  formatDateMedium,
  formatRelativeDay,
  formatTime,
} from "@/lib/store/date-danish";

/**
 * Pickups list page.
 *
 * Simple chronological list of upcoming pickups — the calendar view lives
 * at `/store/pickups/calendar` and the new-pickup flow at `/store/pickups/new`.
 * We default to a 30-day window (matches the mobile app); past pickups
 * aren't shown here — they live under the store's KPI history panel.
 */
export default function PickupsListPage() {
  const storeId = useActiveContext((s) => s.activeStoreId);
  const { data: visits, isLoading, error } = useUpcomingVisits(storeId, 30);

  if (!storeId) {
    return (
      <main className="mx-auto max-w-4xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Afhentninger</h1>
        <p className="mt-3 rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at se afhentninger.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-4xl space-y-6 px-6 py-8 md:px-8">
      <header className="flex items-end justify-between">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            Afhentninger
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Kommende afhentninger i de næste 30 dage.
          </p>
        </div>
        <div className="flex gap-2">
          <Link
            href="/store/pickups/calendar"
            className="rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
          >
            Kalender
          </Link>
          <Link
            href="/store/pickups/new"
            className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark"
          >
            Book afhentning
          </Link>
        </div>
      </header>

      {isLoading && (
        <div className="space-y-2" aria-busy="true">
          {[0, 1, 2].map((i) => (
            <div key={i} className="h-16 animate-pulse rounded-lg bg-drs-page" />
          ))}
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-md border border-[#c0392b]/40 bg-[#fce4e0] p-3 text-sm text-[#c0392b]">
          Kunne ikke indlæse afhentninger.
        </p>
      )}

      {!isLoading && (visits ?? []).length === 0 && (
        <p className="rounded-md border border-dashed border-drs-gray-light bg-white p-8 text-center text-drs-gray">
          Ingen kommende afhentninger.
        </p>
      )}

      <ul className="space-y-2">
        {(visits ?? []).map((v) => (
          <li key={v.id}>
            <Link
              href={`/store/pickups/${v.id}`}
              className="flex items-center justify-between rounded-lg border border-drs-gray-light/30 bg-white p-4 hover:border-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
            >
              <div>
                <p className="font-bold text-drs-gray">
                  {formatRelativeDay(v.scheduledFor)}
                </p>
                <p className="text-sm text-drs-gray-light">
                  {formatDateMedium(v.scheduledFor)} kl. {formatTime(v.scheduledFor)}
                </p>
              </div>
              <StatusPill status={v.status} />
            </Link>
          </li>
        ))}
      </ul>
    </main>
  );
}
