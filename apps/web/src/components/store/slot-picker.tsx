"use client";

import { useMemo } from "react";
import {
  describeSlotAvailability,
  isSlotSelectable,
  type SlotAvailabilityTag,
} from "@/lib/store/slot-rules";
import { formatSlotRange, formatWeekday, formatDateMedium } from "@/lib/store/date-danish";
import type { VisitSlot } from "@/types/visits";

/**
 * Props for {@link SlotPicker}.
 */
export interface SlotPickerProps {
  /** The list of bookable slots returned by GET /api/v1/visits/slots. */
  slots: VisitSlot[];
  /** Currently selected slot's `startUtc`, or `null` when nothing is picked yet. */
  selectedStartUtc: string | null;
  /** Invoked when the user picks a selectable slot — the full slot object is passed up. */
  onSelect: (slot: VisitSlot) => void;
  /** When true, renders a placeholder row instead of the list (host is refetching). */
  isLoading?: boolean;
  /** When non-null, renders below the list as a short warning. */
  warning?: string | null;
}

/**
 * Badge configuration for each availability tag. The slot-picker renders
 * the badge to the right of the time range, mirroring the approved design
 * (SCR-031) exactly.
 */
const BADGE_FOR_TAG: Record<
  SlotAvailabilityTag,
  { className: string; label: string; srLabel: string }
> = {
  "auto-approve": {
    className: "bg-[#eaf5d6] text-drs-green-dark",
    label: "Auto-godkendt",
    srLabel: "godkendes med det samme",
  },
  "approval-req": {
    className: "bg-[#fdeddd] text-[#f47e1f]",
    label: "Kræver godkendelse",
    srLabel: "kræver DRS godkendelse",
  },
  full: {
    className: "bg-drs-gray-light/30 text-drs-gray",
    label: "Fuld",
    srLabel: "kapacitet udsolgt",
  },
  unavailable: {
    className: "bg-drs-gray-light/30 text-drs-gray",
    label: "Ikke tilgængelig",
    srLabel: "ikke tilgængelig",
  },
};

/**
 * Slot picker list for SCR-031 (new pickup) and SCR-032 (reschedule).
 *
 * Renders slots grouped by day. Each slot row shows the time range +
 * an availability badge that reflects the GAP-002 auto-approve rule:
 *
 *   - `auto-approve` → green check, book instantly (> 48h + eligible + available)
 *   - `approval-req` → amber clock, book but wait for DRS approval
 *   - `full`         → disabled grey row
 *   - `unavailable`  → disabled grey row with the `unavailableReason` tooltip
 *
 * Selection is controlled (parent owns the state). The picker simply
 * forwards the slot upward and renders the checkmark next to the chosen
 * row. Disabled rows are still announced to screen readers so blind
 * users can tell the slot exists but is full/closed.
 */
export function SlotPicker({
  slots,
  selectedStartUtc,
  onSelect,
  isLoading = false,
  warning,
}: SlotPickerProps) {
  /**
   * Group slots by local day (Copenhagen). The input array is already
   * sorted by `startUtc` on the server, so grouping preserves the order
   * the user expects.
   */
  const grouped = useMemo(() => {
    const buckets = new Map<string, VisitSlot[]>();
    for (const slot of slots) {
      const d = new Date(slot.startUtc);
      if (Number.isNaN(d.getTime())) continue;
      const key = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(
        d.getDate(),
      ).padStart(2, "0")}`;
      const bucket = buckets.get(key) ?? [];
      bucket.push(slot);
      buckets.set(key, bucket);
    }
    return Array.from(buckets.entries());
  }, [slots]);

  if (isLoading) {
    return (
      <div className="space-y-2" aria-busy="true" aria-live="polite">
        {[0, 1, 2].map((i) => (
          <div
            key={i}
            className="h-14 animate-pulse rounded-lg border border-drs-gray-light/40 bg-drs-page"
          />
        ))}
      </div>
    );
  }

  if (grouped.length === 0) {
    return (
      <p className="rounded-md border border-dashed border-drs-gray-light bg-drs-page p-6 text-center text-sm text-drs-gray">
        Ingen ledige tidsrum i dette vindue.
      </p>
    );
  }

  return (
    <div className="space-y-6">
      {grouped.map(([dayKey, daySlots]) => {
        const first = daySlots[0];
        const dayDate = new Date(first!.startUtc);

        return (
          <section key={dayKey} aria-labelledby={`slot-day-${dayKey}`}>
            <h3
              id={`slot-day-${dayKey}`}
              className="mb-2 text-xs font-bold uppercase tracking-wide text-drs-gray-light"
            >
              {formatWeekday(dayDate)} — {formatDateMedium(dayDate)}
            </h3>

            <ul className="space-y-2">
              {daySlots.map((slot) => {
                const tag = describeSlotAvailability(slot);
                const badge = BADGE_FOR_TAG[tag];
                const selectable = isSlotSelectable(slot);
                const isSelected = slot.startUtc === selectedStartUtc;
                const timeRange = formatSlotRange(slot.startUtc, slot.endUtc);
                const reason =
                  tag === "unavailable" ? slot.unavailableReason ?? null : null;

                return (
                  <li key={slot.startUtc}>
                    <button
                      type="button"
                      disabled={!selectable}
                      aria-pressed={isSelected}
                      aria-label={`${timeRange} — ${badge.srLabel}${
                        reason ? `, ${reason}` : ""
                      }`}
                      onClick={() => selectable && onSelect(slot)}
                      className={[
                        "flex w-full items-center justify-between rounded-lg border px-4 py-3 text-left transition-colors",
                        "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green focus-visible:ring-offset-1",
                        selectable
                          ? "cursor-pointer border-drs-gray-light/40 bg-white hover:border-drs-green hover:bg-[#eaf5d6]/30"
                          : "cursor-not-allowed border-drs-gray-light/40 bg-drs-page",
                        isSelected
                          ? "!border-drs-green !bg-[#eaf5d6] shadow-sm ring-1 ring-drs-green"
                          : "",
                      ].join(" ")}
                    >
                      <div className="flex items-center gap-3">
                        <span className="text-base font-bold text-drs-gray">
                          {timeRange}
                        </span>
                        {selectable && slot.capacityRemaining <= 3 && (
                          <span className="text-xs text-[#f47e1f]">
                            kun {slot.capacityRemaining} tilbage
                          </span>
                        )}
                        {reason && (
                          <span className="text-xs text-drs-gray-light">{reason}</span>
                        )}
                      </div>

                      <span
                        className={`inline-flex items-center rounded-md px-2 py-0.5 text-xs font-semibold ${badge.className}`}
                      >
                        {badge.label}
                      </span>
                    </button>
                  </li>
                );
              })}
            </ul>
          </section>
        );
      })}

      {warning && (
        <p
          role="alert"
          className="rounded-md border border-[#f47e1f]/40 bg-[#fdeddd] p-3 text-sm text-[#f47e1f]"
        >
          {warning}
        </p>
      )}
    </div>
  );
}
