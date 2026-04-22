import { slaBucket, uptimeBucket, formatKpiValue } from "@/lib/regional/kpi-format";
import type { RegionStoreRow } from "@/types/kpi";

/**
 * Props for {@link SlaHeatmap}.
 */
export interface SlaHeatmapProps {
  /** Rows to render — one cell per store. */
  rows: readonly RegionStoreRow[];
  /** Which metric drives the cell colour: `"sla"` or `"uptime"`. */
  metric?: "sla" | "uptime";
  /** Optional max cells per row — defaults to 6 for a tidy 2-row layout of 12 stores. */
  columns?: number;
}

const BUCKET_BG: Record<"green" | "amber" | "red", string> = {
  green: "bg-drs-green/20 text-drs-green-dark border-drs-green/40",
  amber: "bg-[#fdeddd] text-[#f47e1f] border-[#f4c83f]/60",
  red: "bg-[#fce4e0] text-red-600 border-red-500/40",
};

/**
 * Heatmap grid of store-status cells for the SCR-070 region overview.
 *
 * Each cell shows store name + the metric value coloured by its bucket. The
 * metric defaults to `"sla"` (SLA compliance %) since that's the Distriktchef's
 * primary trigger; swap to `"uptime"` for the uptime view.
 *
 * Accessibility:
 *   - The bucket colour is supplemented with an explicit text value so the
 *     grid is readable without colour perception.
 *   - Each cell has an aria-label spelling out the metric in Danish.
 */
export function SlaHeatmap({ rows, metric = "sla", columns = 6 }: SlaHeatmapProps) {
  if (rows.length === 0) {
    return (
      <p className="text-sm text-drs-gray-light">
        Ingen butikker i distriktet for den valgte periode.
      </p>
    );
  }

  return (
    <ul
      role="list"
      className="grid gap-2"
      style={{ gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))` }}
    >
      {rows.map((row) => {
        const raw = metric === "sla" ? row.slaCompliance : row.uptime;
        const bucket = metric === "sla" ? slaBucket(raw) : uptimeBucket(raw);
        const label = metric === "sla" ? "SLA" : "Oppetid";
        const valueText = formatKpiValue(raw, "percent");
        return (
          <li
            key={row.storeId}
            className={[
              "rounded-drs border p-3",
              BUCKET_BG[bucket],
              !row.active && "opacity-60",
            ]
              .filter(Boolean)
              .join(" ")}
            aria-label={`${row.storeName}: ${label} ${valueText} procent`}
          >
            <div className="truncate text-[11px] font-bold uppercase tracking-wider opacity-80">
              {row.storeName}
            </div>
            <div className="mt-1 font-display text-lg font-bold tabular-nums">
              {valueText}
              <span className="ml-1 text-sm opacity-80">%</span>
            </div>
            <div className="mt-1 text-[11px] opacity-80">
              {row.openCases > 0
                ? `${row.openCases} ${row.openCases === 1 ? "åben sag" : "åbne sager"}`
                : "Ingen åbne sager"}
            </div>
          </li>
        );
      })}
    </ul>
  );
}
