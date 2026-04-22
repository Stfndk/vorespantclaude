"use client";

import Link from "next/link";
import { useMemo, useState } from "react";
import { useActiveContext } from "@/stores/active-context";
import { useRvmAlarms } from "@/hooks/use-rvm";
import { AlarmSeverityPill } from "@/components/store/alarm-severity-pill";
import { formatTime, formatRelativeDay } from "@/lib/store/date-danish";
import type { RvmAlarm, RvmAlarmSeverity } from "@/types/rvm";

/**
 * SCR-011 — Alarm list.
 *
 * Renders the active alarms for the current store, grouped by severity
 * (P1 first). A tab bar lets the user filter by severity; the "Alle" tab
 * is the default.
 *
 * We intentionally don't paginate — active alarms are bounded (usually
 * <50 per store) and the mobile app mirrors this by loading up to 50
 * in one shot. If the count grows, we'll swap the single query for an
 * infinite list like the notifications inbox.
 */
export default function AlarmsListPage() {
  const storeId = useActiveContext((s) => s.activeStoreId);
  const { data: alarms, isLoading, error } = useRvmAlarms(storeId, 50);
  const [filter, setFilter] = useState<"all" | RvmAlarmSeverity>("all");

  const { allActive, counts, visible } = useMemo(() => {
    const active = (alarms ?? []).filter((a) => !a.clearedAt);
    const byP = {
      p1: active.filter((a) => a.severity === "p1"),
      p2: active.filter((a) => a.severity === "p2"),
      p3: active.filter((a) => a.severity === "p3"),
    };
    return {
      allActive: active,
      counts: {
        all: active.length,
        p1: byP.p1.length,
        p2: byP.p2.length,
        p3: byP.p3.length,
      },
      visible: filter === "all" ? active : active.filter((a) => a.severity === filter),
    };
  }, [alarms, filter]);

  if (!storeId) {
    return (
      <main className="mx-auto max-w-4xl px-8 py-10">
        <h1 className="font-display text-2xl text-drs-green-dark">Alarmer</h1>
        <p className="mt-3 rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-drs-gray">
          Vælg en butik for at se alarmer.
        </p>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-4xl space-y-6 px-6 py-8 md:px-8">
      <header className="flex items-end justify-between">
        <div>
          <h1 className="font-display text-3xl font-bold text-drs-green-dark">
            Alarmer
          </h1>
          <p className="mt-1 text-sm text-drs-gray-light">
            Aktive RVM-alarmer for din butik.
          </p>
        </div>
        <Link
          href="/store/alarms/new-case"
          className="rounded-md bg-drs-green px-4 py-2 text-sm font-semibold text-white shadow-sm transition-colors hover:bg-drs-green-dark focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-2"
        >
          Opret servicesag
        </Link>
      </header>

      {/* Severity tabs */}
      <div role="tablist" aria-label="Filtrer på alvorsgrad" className="flex gap-2">
        <TabButton
          current={filter}
          value="all"
          count={counts.all}
          label="Alle"
          onSelect={setFilter}
        />
        <TabButton current={filter} value="p1" count={counts.p1} label="P1" onSelect={setFilter} />
        <TabButton current={filter} value="p2" count={counts.p2} label="P2" onSelect={setFilter} />
        <TabButton current={filter} value="p3" count={counts.p3} label="P3" onSelect={setFilter} />
      </div>

      {isLoading && (
        <div className="space-y-2" aria-busy="true">
          {[0, 1, 2].map((i) => (
            <div key={i} className="h-20 animate-pulse rounded-lg bg-drs-page" />
          ))}
        </div>
      )}

      {error && (
        <p role="alert" className="rounded-md border border-[#c0392b]/40 bg-[#fce4e0] p-3 text-sm text-[#c0392b]">
          Kunne ikke indlæse alarmer. Prøv igen om lidt.
        </p>
      )}

      {!isLoading && visible.length === 0 && (
        <p className="rounded-md border border-dashed border-drs-gray-light bg-white p-8 text-center text-drs-gray">
          {filter === "all" ? "Ingen aktive alarmer." : `Ingen ${filter.toUpperCase()}-alarmer.`}
        </p>
      )}

      <ul className="space-y-2">
        {visible.map((a) => (
          <AlarmRow key={a.id} alarm={a} />
        ))}
      </ul>

      {allActive.length > 0 && visible.length > 0 && (
        <p className="text-xs text-drs-gray-light">
          Viser {visible.length} af {allActive.length} aktive alarmer.
        </p>
      )}
    </main>
  );
}

/**
 * Single alarm row. Links to `/store/alarms/[id]` — that route handles
 * both the detail view and the confirm-reset sub-flow.
 */
function AlarmRow({ alarm }: { alarm: RvmAlarm }) {
  return (
    <li>
      <Link
        href={`/store/alarms/${alarm.id}`}
        className="flex items-start gap-3 rounded-lg border border-drs-gray-light/30 bg-white p-4 transition-colors hover:border-drs-green focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green"
        style={{
          borderLeftWidth: 4,
          borderLeftColor:
            alarm.severity === "p1"
              ? "#c0392b"
              : alarm.severity === "p2"
                ? "#f47e1f"
                : alarm.severity === "p3"
                  ? "#f4c83f"
                  : "transparent",
        }}
      >
        <AlarmSeverityPill severity={alarm.severity} />
        <div className="min-w-0 flex-1">
          <div className="flex items-baseline justify-between gap-2">
            <p className="truncate font-bold text-drs-gray">
              {alarm.rvmSerial} · {alarm.alarmCode}
            </p>
            <span className="shrink-0 text-xs text-drs-gray-light">
              {formatRelativeDay(alarm.occurredAt)} · {formatTime(alarm.occurredAt)}
            </span>
          </div>
          {alarm.description && (
            <p className="mt-1 line-clamp-2 text-sm text-drs-gray-light">
              {alarm.description}
            </p>
          )}
        </div>
      </Link>
    </li>
  );
}

/**
 * Tab pill. Uses `aria-selected` + `role="tab"` so screen readers
 * announce the filter state correctly.
 */
function TabButton<T extends string>({
  current,
  value,
  count,
  label,
  onSelect,
}: {
  current: T;
  value: T;
  count: number;
  label: string;
  onSelect: (v: T) => void;
}) {
  const active = current === value;
  return (
    <button
      role="tab"
      aria-selected={active}
      onClick={() => onSelect(value)}
      className={[
        "inline-flex items-center gap-1 rounded-full border px-3 py-1 text-sm font-semibold transition-colors",
        active
          ? "border-drs-gray bg-drs-gray text-white"
          : "border-drs-gray-light/40 bg-white text-drs-gray hover:border-drs-green",
      ].join(" ")}
    >
      {label}
      <span
        className={[
          "rounded-full px-1.5 text-xs",
          active ? "bg-white/25 text-white" : "bg-drs-page text-drs-gray-light",
        ].join(" ")}
      >
        {count}
      </span>
    </button>
  );
}
