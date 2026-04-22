"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useVisitCalendar } from "@/hooks/use-visits";
import { CalendarGrid } from "@/components/store/calendar-grid";

/**
 * SCR-030 — Pickup calendar.
 *
 * Month-scoped view of all booked + requested pickups. Selecting a day
 * routes to `/store/pickups/new?date=YYYY-MM-DD` so the new-pickup
 * flow opens pre-seeded on that day.
 *
 * Month navigation is state-local; it doesn't reach the URL. `?month=YYYY-MM`
 * could be supported later if deep-linking proves useful, but for now
 * the shell's back/forward buttons behave as expected: leaving the page
 * and returning starts fresh on the current month.
 */
export default function PickupCalendarPage() {
  const storeId = useActiveContext((s) => s.activeStoreId);
  const router = useRouter();
  const today = new Date();
  const [year, setYear] = useState(today.getFullYear());
  const [month, setMonth] = useState(today.getMonth() + 1);

  const { data: visits, isLoading } = useVisitCalendar({ storeId, year, month });

  if (!storeId) {
    return (
      <main className="mx-auto max-w-4xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Kalender</h1>
        <p className="mt-3 rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at se kalenderen.
        </p>
      </main>
    );
  }

  const monthLabel = new Intl.DateTimeFormat("da-DK", {
    month: "long",
    year: "numeric",
    timeZone: "Europe/Copenhagen",
  }).format(new Date(year, month - 1, 1));

  const prevMonth = () => {
    if (month === 1) {
      setMonth(12);
      setYear(year - 1);
    } else {
      setMonth(month - 1);
    }
  };
  const nextMonth = () => {
    if (month === 12) {
      setMonth(1);
      setYear(year + 1);
    } else {
      setMonth(month + 1);
    }
  };

  return (
    <main className="mx-auto max-w-4xl space-y-6 px-6 py-8 md:px-8">
      <header className="flex items-end justify-between">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            Kalender
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Oversigt over afhentninger. Klik på en dag for at booke.
          </p>
        </div>
        <Link
          href="/store/pickups/new"
          className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm hover:bg-drs-green-dark"
        >
          Book afhentning
        </Link>
      </header>

      <div className="flex items-center justify-between">
        <button
          type="button"
          onClick={prevMonth}
          aria-label="Forrige måned"
          className="rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
        >
          ← Forrige
        </button>
        <h2 className="font-display text-xl font-bold capitalize text-drs-gray">
          {monthLabel}
        </h2>
        <button
          type="button"
          onClick={nextMonth}
          aria-label="Næste måned"
          className="rounded-md border border-drs-gray-light/40 bg-white px-3 py-2 text-sm font-semibold text-drs-gray hover:border-drs-green"
        >
          Næste →
        </button>
      </div>

      <CalendarGrid
        year={year}
        month={month}
        visits={(visits ?? []).map((v) => ({
          id: v.id,
          scheduledFor: v.scheduledFor,
          status: v.status,
        }))}
        isLoading={isLoading}
        onDaySelect={(iso) => router.push(`/store/pickups/new?date=${iso}`)}
      />
    </main>
  );
}
