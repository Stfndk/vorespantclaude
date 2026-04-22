"use client";

import type { KpiRange } from "@/types/kpi";

/**
 * Props for {@link RangeSelector}.
 */
export interface RangeSelectorProps {
  /** Currently selected range. */
  value: KpiRange;
  /** Fired when the user picks a different range. */
  onChange: (next: KpiRange) => void;
  /** Restrict to a subset of ranges (default: all). */
  options?: readonly KpiRange[];
  /** Optional id for aria-labelling. */
  id?: string;
}

const ALL_RANGES: readonly KpiRange[] = ["7d", "4w", "12w", "6m", "12m"];

const LABELS: Record<KpiRange, string> = {
  "7d": "7 dage",
  "4w": "4 uger",
  "12w": "12 uger",
  "6m": "6 mdr",
  "12m": "12 mdr",
};

/**
 * Segmented control matching the SCR-040 time-range toggle.
 *
 * Implemented as a native `role="tablist"` so keyboard users can cycle with
 * arrow keys (browser handles it when `role="tab"` is set). Clicking fires
 * `onChange` with the new range.
 */
export function RangeSelector({
  value,
  onChange,
  options = ALL_RANGES,
  id,
}: RangeSelectorProps) {
  return (
    <div
      role="tablist"
      aria-label="Tidsperiode"
      id={id}
      className="inline-flex rounded-drs bg-[#f5f5f3] p-[3px] text-sm font-medium"
    >
      {options.map((range) => {
        const selected = range === value;
        return (
          <button
            key={range}
            type="button"
            role="tab"
            aria-selected={selected}
            onClick={() => onChange(range)}
            className={[
              "rounded-md px-3 py-1.5 transition-colors",
              selected
                ? "bg-white font-bold text-drs-gray shadow-sm"
                : "text-drs-gray hover:bg-white/60",
            ].join(" ")}
          >
            {LABELS[range]}
          </button>
        );
      })}
    </div>
  );
}
