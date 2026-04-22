"use client";

import clsx from "clsx";
import type { InboxFilter } from "@/types/notifications";

/**
 * The three filter chips above the inbox list — Alle / Ulæste / Vigtige.
 *
 * Rendered as a `role="tablist"` so assistive tech announces the selected
 * chip as a tab. The parent wires `onChange` to flip the active filter.
 */
export interface NotificationsFiltersProps {
  value: InboxFilter;
  onChange: (next: InboxFilter) => void;
  totalCount: number;
  unreadCount: number;
  importantCount: number;
}

interface Chip {
  key: InboxFilter;
  label: string;
  count: number;
}

export function NotificationsFilters({
  value,
  onChange,
  totalCount,
  unreadCount,
  importantCount,
}: NotificationsFiltersProps) {
  const chips: Chip[] = [
    { key: "all", label: "Alle", count: totalCount },
    { key: "unread", label: "Ulæste", count: unreadCount },
    { key: "important", label: "Vigtige", count: importantCount },
  ];

  return (
    <div
      role="tablist"
      aria-label="Filtrer notifikationer"
      className="flex gap-5 border-b border-[#e4e4e2] bg-white px-4"
    >
      {chips.map((chip) => {
        const active = value === chip.key;
        return (
          <button
            key={chip.key}
            type="button"
            role="tab"
            aria-selected={active}
            aria-controls="notifications-list"
            tabIndex={active ? 0 : -1}
            onClick={() => onChange(chip.key)}
            className={clsx(
              "flex items-center gap-1.5 border-b-2 py-3 text-[13px] font-semibold transition-colors",
              "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
              active
                ? "border-drs-green text-drs-gray"
                : "border-transparent text-drs-gray-light hover:text-drs-gray",
            )}
          >
            <span>{chip.label}</span>
            {chip.count > 0 && (
              <span
                className={clsx(
                  "min-w-[18px] rounded-lg px-1.5 py-0.5 text-[10px] font-bold text-white",
                  active ? "bg-drs-green-dark" : "bg-drs-green",
                )}
              >
                {chip.count}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}
