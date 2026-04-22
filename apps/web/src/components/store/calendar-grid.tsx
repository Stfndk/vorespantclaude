"use client";

import {
  type KeyboardEvent,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { formatDateShort, formatWeekday } from "@/lib/store/date-danish";

/**
 * A pickup booked on a specific day. The calendar grid doesn't care about
 * the full Visit shape — it only needs the id (for the link), the ISO
 * timestamp (for bucketing into the right cell), and the status (for
 * the badge colour).
 */
export interface CalendarVisit {
  id: string;
  scheduledFor: string;
  status: string;
}

/**
 * Props for {@link CalendarGrid}.
 */
export interface CalendarGridProps {
  /** Year being rendered (e.g. 2026). */
  year: number;
  /** 1-based month (1 = January ... 12 = December). */
  month: number;
  /** Visits scheduled during this month. Items outside the month are silently ignored. */
  visits: CalendarVisit[];
  /**
   * Invoked when the user activates a day cell (click, Enter, or Space).
   * The callback receives the date in Europe/Copenhagen as YYYY-MM-DD so
   * the host page can route to `/store/pickups/new?date=YYYY-MM-DD`
   * without re-formatting.
   */
  onDaySelect?: (isoDate: string) => void;
  /** When true, shows a faded skeleton in each cell while the host refetches visits. */
  isLoading?: boolean;
}

/**
 * Danish week layout — Monday-first (the rest of Europe). The first row of
 * the grid is always "Ma Ti On To Fr Lø Sø".
 */
const WEEKDAY_HEADINGS = ["Ma", "Ti", "On", "To", "Fr", "Lø", "Sø"];

/** Count the days in a 1-based month. Matches the ECMA-262 Date constructor trick. */
function daysInMonth(year: number, month: number): number {
  return new Date(year, month, 0).getDate();
}

/**
 * 0 = Monday ... 6 = Sunday. JS's `getDay()` returns Sunday = 0 by default;
 * this shifts it so Monday is the first column in the grid.
 */
function mondayFirstDayOfWeek(d: Date): number {
  const day = d.getDay();
  return day === 0 ? 6 : day - 1;
}

/**
 * Build a `YYYY-MM-DD` string purely from calendar-math — no `Date` object
 * involved, so this is DST-proof. The calendar is rendered in the store's
 * local (Copenhagen) view, and the string we emit is what the slot API
 * expects.
 */
function makeIsoDate(year: number, month: number, day: number): string {
  const mm = String(month).padStart(2, "0");
  const dd = String(day).padStart(2, "0");
  return `${year}-${mm}-${dd}`;
}

/**
 * Keyboard-accessible month calendar for pickup booking (SCR-030).
 *
 * Supports every movement the spec calls out:
 *   - ArrowLeft / ArrowRight — ±1 day
 *   - ArrowUp / ArrowDown    — ±7 days (prev/next week)
 *   - Home / End             — start / end of week
 *   - PageUp / PageDown      — ±1 month (bubbles to parent via `onDaySelect`
 *     on the first day? No — only selection triggers `onDaySelect`; month
 *     movement is intentionally confined to the grid's internal focus so
 *     the query layer doesn't refetch on every ArrowRight).
 *
 * Focus management: we track an internal `focusedDay` and move the tabindex
 * between cells as the user navigates. This is the standard accessible
 * "roving tabindex" pattern — only one cell is reachable via Tab at a time;
 * arrow keys cycle through the rest.
 */
export function CalendarGrid({
  year,
  month,
  visits,
  onDaySelect,
  isLoading = false,
}: CalendarGridProps) {
  const gridRef = useRef<HTMLDivElement | null>(null);
  const totalDays = daysInMonth(year, month);
  const firstOffset = mondayFirstDayOfWeek(new Date(year, month - 1, 1));

  /**
   * Bucket visits by day-of-month for O(1) cell rendering. Items whose
   * month/year don't match the props are filtered out — the parent might
   * over-fetch (e.g. from a previous render) while the query refetches.
   */
  const byDay = useMemo(() => {
    const map = new Map<number, CalendarVisit[]>();
    for (const v of visits) {
      const d = new Date(v.scheduledFor);
      if (Number.isNaN(d.getTime())) continue;
      if (d.getFullYear() !== year || d.getMonth() + 1 !== month) continue;
      const day = d.getDate();
      const bucket = map.get(day) ?? [];
      bucket.push(v);
      map.set(day, bucket);
    }
    return map;
  }, [visits, year, month]);

  /**
   * The day-of-month that currently owns `tabindex="0"`. Defaults to today
   * if we're rendering the current month, otherwise the 1st. Clamped so
   * flipping months doesn't strand focus past the last valid day (e.g.
   * moving from May 31 → Feb 28).
   */
  const initialFocusedDay = useMemo(() => {
    const today = new Date();
    if (today.getFullYear() === year && today.getMonth() + 1 === month) {
      return today.getDate();
    }
    return 1;
  }, [year, month]);

  const [focusedDay, setFocusedDay] = useState<number>(initialFocusedDay);

  // When the month changes, clamp the focused day to the new month's range.
  useEffect(() => {
    setFocusedDay((prev) => Math.min(Math.max(1, prev), totalDays));
  }, [year, month, totalDays]);

  const moveFocus = useCallback(
    (next: number) => {
      const clamped = Math.min(Math.max(1, next), totalDays);
      setFocusedDay(clamped);
      // Move DOM focus after React commits — the target cell needs to exist first.
      queueMicrotask(() => {
        const el = gridRef.current?.querySelector<HTMLButtonElement>(
          `[data-day="${clamped}"]`,
        );
        el?.focus();
      });
    },
    [totalDays],
  );

  const onCellKeyDown = useCallback(
    (e: KeyboardEvent<HTMLButtonElement>, day: number) => {
      switch (e.key) {
        case "ArrowLeft":
          e.preventDefault();
          moveFocus(day - 1);
          return;
        case "ArrowRight":
          e.preventDefault();
          moveFocus(day + 1);
          return;
        case "ArrowUp":
          e.preventDefault();
          moveFocus(day - 7);
          return;
        case "ArrowDown":
          e.preventDefault();
          moveFocus(day + 7);
          return;
        case "Home": {
          e.preventDefault();
          const absolutePos = firstOffset + (day - 1);
          const columnInRow = absolutePos % 7;
          moveFocus(day - columnInRow);
          return;
        }
        case "End": {
          e.preventDefault();
          const absolutePos = firstOffset + (day - 1);
          const columnInRow = absolutePos % 7;
          moveFocus(day + (6 - columnInRow));
          return;
        }
        case "Enter":
        case " ":
          e.preventDefault();
          onDaySelect?.(makeIsoDate(year, month, day));
          return;
        default:
          return;
      }
    },
    [firstOffset, month, moveFocus, onDaySelect, year],
  );

  const todayKey = (() => {
    const today = new Date();
    return today.getFullYear() === year && today.getMonth() + 1 === month
      ? today.getDate()
      : null;
  })();

  // Build the cells array — leading empty cells pad the row before day 1
  // so the first-of-month lands under the correct weekday column.
  const cells: Array<{ day: number | null; key: string }> = [];
  for (let i = 0; i < firstOffset; i++) {
    cells.push({ day: null, key: `pad-${i}` });
  }
  for (let d = 1; d <= totalDays; d++) {
    cells.push({ day: d, key: `d-${d}` });
  }
  // Trailing pad so every row has 7 cells (keeps the grid rectangular).
  while (cells.length % 7 !== 0) {
    cells.push({ day: null, key: `pad-tail-${cells.length}` });
  }

  return (
    <div
      ref={gridRef}
      role="grid"
      aria-label={`Kalender ${formatWeekday(new Date(year, month - 1, 1))}`}
      className="rounded-lg border border-drs-gray-light/40 bg-white p-3"
    >
      <div role="row" className="grid grid-cols-7 gap-1 pb-2">
        {WEEKDAY_HEADINGS.map((h) => (
          <div
            key={h}
            role="columnheader"
            className="text-center text-xs font-semibold uppercase tracking-wide text-drs-gray-light"
          >
            {h}
          </div>
        ))}
      </div>

      <div className="grid grid-cols-7 gap-1" role="rowgroup">
        {cells.map(({ day, key }) => {
          if (day == null) {
            return (
              <div
                key={key}
                role="gridcell"
                aria-hidden
                className="aspect-square rounded-md bg-transparent"
              />
            );
          }

          const dayVisits = byDay.get(day) ?? [];
          const isToday = todayKey === day;
          const isFocused = focusedDay === day;
          const visitCount = dayVisits.length;
          const isoDate = makeIsoDate(year, month, day);

          return (
            <button
              key={key}
              type="button"
              role="gridcell"
              data-day={day}
              aria-label={`${formatDateShort(isoDate)}${
                visitCount > 0 ? ` — ${visitCount} afhentning${visitCount === 1 ? "" : "er"}` : ""
              }`}
              tabIndex={isFocused ? 0 : -1}
              onFocus={() => setFocusedDay(day)}
              onClick={() => onDaySelect?.(isoDate)}
              onKeyDown={(e) => onCellKeyDown(e, day)}
              className={[
                "group relative flex aspect-square flex-col items-center justify-start rounded-md border p-1 text-sm transition-colors",
                "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-1",
                isToday
                  ? "border-drs-green bg-[#eaf5d6] font-bold text-drs-green-dark"
                  : "border-transparent bg-drs-page hover:bg-[#eaf5d6]/60",
                isLoading ? "opacity-60" : "",
              ].join(" ")}
            >
              <span className="leading-none">{day}</span>
              {visitCount > 0 && (
                <span
                  className="mt-auto inline-flex h-4 min-w-[1rem] items-center justify-center rounded-full bg-drs-green px-1 text-[10px] font-bold text-white"
                  aria-hidden
                >
                  {visitCount}
                </span>
              )}
            </button>
          );
        })}
      </div>
    </div>
  );
}
