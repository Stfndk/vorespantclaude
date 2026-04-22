"use client";

import Link from "next/link";
import { useActiveContext } from "@/stores/active-context";
import { useUpcomingVisits } from "@/hooks/use-visits";
import { useOpenCases, useRvmAlarms } from "@/hooks/use-rvm";
import { AlarmSeverityPill } from "@/components/store/alarm-severity-pill";
import { StatusPill } from "@/components/store/status-pill";
import {
  formatDateTime,
  formatRelativeDay,
  formatTime,
} from "@/lib/store/date-danish";

/**
 * "I dag" — the store dashboard (SCR-003).
 *
 * Ported from the mobile app's Today screen, laid out for desktop. Four
 * primary sections:
 *
 *   1. **Today's pickup card** — the next scheduled visit, with time and
 *      slot auto-approve state. One-click path to the pickup detail.
 *   2. **RVM alarms strip** — up to 3 active alarms, ordered by severity.
 *      Each card links to `/store/alarms/[id]` for the detail + reset.
 *   3. **Active service cases strip** — what cases the store has open
 *      against its RVMs. Mirrors the mobile app's wash-area strip.
 *   4. **Quick actions grid** — static links to the four primary store
 *      actions (book pickup, new service case, calendar, notifications).
 *
 * When `activeStoreId` is `null` (multi-store operators like a Distriktchef
 * who haven't selected a store yet), the page renders a friendly "pick a
 * store" prompt instead of fanning out across all stores.
 */
export default function StoreTodayPage() {
  const storeId = useActiveContext((s) => s.activeStoreId);

  const {
    data: visits,
    isLoading: visitsLoading,
  } = useUpcomingVisits(storeId, 14);

  const { data: alarms, isLoading: alarmsLoading } = useRvmAlarms(storeId, 10);
  const { data: cases, isLoading: casesLoading } = useOpenCases(storeId);

  if (!storeId) {
    return (
      <main className="mx-auto max-w-5xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">I dag</h1>
        <p className="mt-3 rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik i toppen af siden for at se dagens overblik.
        </p>
      </main>
    );
  }

  const nextVisit = visits?.[0];
  const upcomingRest = (visits ?? []).slice(1, 4);
  const topAlarms = (alarms ?? [])
    .filter((a) => !a.clearedAt)
    .slice(0, 3);
  const activeCases = (cases ?? []).slice(0, 3);

  return (
    <main className="mx-auto max-w-5xl space-y-8 px-6 py-8 md:px-8">
      <header>
        <h1 className="font-display text-3xl font-bold text-drs-green-dark">I dag</h1>
        <p className="mt-1 text-sm text-drs-gray-light">
          Overblik over afhentninger, alarmer og åbne sager for din butik.
        </p>
      </header>

      {/* Hero: next pickup */}
      <section aria-labelledby="next-pickup-heading">
        <h2
          id="next-pickup-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Næste afhentning
        </h2>

        {visitsLoading ? (
          <div className="h-32 animate-pulse rounded-lg bg-drs-page" />
        ) : nextVisit ? (
          <Link
            href={`/store/pickups/${nextVisit.id}`}
            className="flex items-center justify-between rounded-lg border border-drs-green/30 bg-[#eaf5d6] p-5 transition-shadow hover:shadow-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
          >
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-drs-green-dark">
                {formatRelativeDay(nextVisit.scheduledFor)}
              </p>
              <p className="mt-1 text-2xl font-bold text-drs-gray">
                {formatTime(nextVisit.scheduledFor)}
              </p>
              <p className="mt-1 text-sm text-drs-gray-light">
                {formatDateTime(nextVisit.scheduledFor)}
              </p>
            </div>
            <StatusPill status={nextVisit.status} />
          </Link>
        ) : (
          <div className="rounded-lg border border-dashed border-drs-gray-light bg-white p-6 text-center">
            <p className="text-drs-gray">Ingen afhentninger planlagt.</p>
            <Link
              href="/store/pickups/new"
              className="mt-3 inline-block text-sm font-semibold text-drs-green-dark underline"
            >
              Book en afhentning
            </Link>
          </div>
        )}

        {upcomingRest.length > 0 && (
          <ul className="mt-3 space-y-2">
            {upcomingRest.map((v) => (
              <li key={v.id}>
                <Link
                  href={`/store/pickups/${v.id}`}
                  className="flex items-center justify-between rounded-md border border-drs-gray-light/30 bg-white px-4 py-2 text-sm hover:border-drs-green"
                >
                  <span className="text-drs-gray">
                    {formatRelativeDay(v.scheduledFor)} · {formatTime(v.scheduledFor)}
                  </span>
                  <StatusPill status={v.status} />
                </Link>
              </li>
            ))}
          </ul>
        )}
      </section>

      {/* RVM alarms */}
      <section aria-labelledby="alarms-heading">
        <div className="mb-3 flex items-end justify-between">
          <h2
            id="alarms-heading"
            className="text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            RVM alarmer
          </h2>
          {(alarms ?? []).length > 3 && (
            <Link
              href="/store/alarms"
              className="text-sm font-semibold text-drs-green-dark hover:underline"
            >
              Se alle ({alarms?.length})
            </Link>
          )}
        </div>

        {alarmsLoading ? (
          <div className="h-20 animate-pulse rounded-lg bg-drs-page" />
        ) : topAlarms.length === 0 ? (
          <p className="rounded-md border border-dashed border-drs-gray-light bg-white p-4 text-center text-sm text-drs-gray">
            Ingen aktive alarmer.
          </p>
        ) : (
          <ul className="space-y-2">
            {topAlarms.map((a) => (
              <li key={a.id}>
                <Link
                  href={`/store/alarms/${a.id}`}
                  className="flex items-center gap-3 rounded-lg border border-drs-gray-light/30 bg-white p-3 hover:border-drs-green"
                >
                  <AlarmSeverityPill severity={a.severity} />
                  <div className="min-w-0 flex-1">
                    <p className="truncate font-semibold text-drs-gray">
                      {a.rvmSerial} · {a.alarmCode}
                    </p>
                    {a.description && (
                      <p className="truncate text-xs text-drs-gray-light">
                        {a.description}
                      </p>
                    )}
                  </div>
                  <span className="text-xs text-drs-gray-light">
                    {formatTime(a.occurredAt)}
                  </span>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </section>

      {/* Active service cases */}
      <section aria-labelledby="cases-heading">
        <div className="mb-3 flex items-end justify-between">
          <h2
            id="cases-heading"
            className="text-xs font-bold uppercase tracking-wide text-drs-gray-light"
          >
            Åbne sager
          </h2>
          <Link
            href="/store/alarms/new-case"
            className="text-sm font-semibold text-drs-green-dark hover:underline"
          >
            Opret ny sag
          </Link>
        </div>

        {casesLoading ? (
          <div className="h-20 animate-pulse rounded-lg bg-drs-page" />
        ) : activeCases.length === 0 ? (
          <p className="rounded-md border border-dashed border-drs-gray-light bg-white p-4 text-center text-sm text-drs-gray">
            Ingen åbne servicesager.
          </p>
        ) : (
          <ul className="space-y-2">
            {activeCases.map((c) => (
              <li
                key={c.id}
                className="flex items-center gap-3 rounded-lg border border-drs-gray-light/30 bg-white p-3"
              >
                <div className="min-w-0 flex-1">
                  <p className="truncate font-semibold text-drs-gray">
                    {c.rvmSerial}
                  </p>
                  <p className="truncate text-xs text-drs-gray-light">
                    {c.description}
                  </p>
                </div>
                <StatusPill status={c.status} />
              </li>
            ))}
          </ul>
        )}
      </section>

      {/* Quick actions */}
      <section aria-labelledby="quick-heading">
        <h2
          id="quick-heading"
          className="mb-3 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
        >
          Hurtige handlinger
        </h2>
        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          <QuickAction href="/store/pickups/new" label="Book afhentning" />
          <QuickAction href="/store/pickups/calendar" label="Åbn kalender" />
          <QuickAction href="/store/alarms" label="Se alarmer" />
          <QuickAction href="/store/alarms/new-case" label="Ny servicesag" />
        </div>
      </section>
    </main>
  );
}

/** Small square tile used by the quick-actions grid. */
function QuickAction({ href, label }: { href: string; label: string }) {
  return (
    <Link
      href={href}
      className="flex aspect-square items-end rounded-lg border border-drs-gray-light/40 bg-white p-3 text-sm font-semibold text-drs-gray transition-all hover:-translate-y-0.5 hover:border-drs-green hover:text-drs-green-dark focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
    >
      {label}
    </Link>
  );
}
