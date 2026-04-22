import Link from "next/link";
import { formatDeltaLabel, formatKpiValue } from "@/lib/regional/kpi-format";
import type { KpiCard as KpiCardData } from "@/types/kpi";
import { Sparkline } from "./sparkline";

/**
 * Props for {@link KpiCard}.
 */
export interface KpiCardProps {
  /** Raw card payload from the API. */
  card: KpiCardData;
  /**
   * Optional `href` — when set, the whole card becomes a link (used on SCR-040
   * to drill into the trend detail).
   */
  href?: string;
  /** Compact variant is used by the region-overview summary strip on SCR-070. */
  compact?: boolean;
}

const KIND_BY_METRIC: Record<string, "percent" | "count" | "minutes" | "raw"> = {
  uptime: "percent",
  "sla-compliance": "percent",
  "units-collected": "count",
  "open-cases": "count",
  "container-fill": "percent",
  "reset-count": "count",
};

/**
 * Single KPI card matching the SCR-040 design. Renders label, value, sparkline,
 * period-on-period delta, and target. Hover/focus raises the card slightly to
 * signal interactivity when `href` is set.
 *
 * Accessibility:
 *   - The delta direction is encoded in both colour and a leading glyph so
 *     colour-blind users still see ▲/▼.
 *   - The sparkline is marked decorative (`aria-hidden`); the card's own
 *     aria-label carries the same information as text.
 */
export function KpiCard({ card, href, compact }: KpiCardProps) {
  const kind = KIND_BY_METRIC[card.metric] ?? "raw";
  const valueText = formatKpiValue(card.value, kind);
  const deltaText = formatDeltaLabel(card.deltaPercent);
  const targetText =
    card.target !== null ? `Mål: ${formatKpiValue(card.target, kind)}` : null;

  const deltaClass =
    card.direction === "up"
      ? "text-drs-green-dark"
      : card.direction === "down"
        ? "text-red-600"
        : "text-drs-gray-light";

  const ariaLabel = [
    card.label,
    `${valueText}${card.unit ? " " + card.unit : ""}`,
    `Ændring: ${deltaText}`,
    targetText,
  ]
    .filter(Boolean)
    .join(". ");

  const body = (
    <>
      <div className="text-[11px] font-bold uppercase tracking-wider text-drs-gray-light">
        {card.label}
      </div>
      <div className="mt-1 flex items-baseline gap-1">
        <span
          className={
            compact
              ? "font-display text-2xl font-bold tabular-nums text-drs-gray"
              : "font-display text-3xl font-bold tabular-nums text-drs-gray"
          }
        >
          {valueText}
        </span>
        {card.unit && (
          <span className="text-base font-medium text-drs-gray-light">{card.unit}</span>
        )}
      </div>
      {!compact && (
        <div className="mt-2" aria-hidden="true">
          <Sparkline
            points={card.sparkline}
            width={200}
            height={30}
            stroke="var(--drs-green)"
            fill="var(--drs-green)"
            fillOpacity={0.15}
          />
        </div>
      )}
      <div className="mt-2 flex items-center justify-between text-xs">
        <span className={`font-bold ${deltaClass}`}>{deltaText}</span>
        {targetText && <span className="text-drs-gray-light">{targetText}</span>}
      </div>
    </>
  );

  const className = [
    "block rounded-drs border border-drs-gray-light/30 bg-white p-4",
    "transition-shadow",
    href && "hover:shadow-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
  ]
    .filter(Boolean)
    .join(" ");

  if (href) {
    return (
      <Link href={href} className={className} aria-label={ariaLabel}>
        {body}
      </Link>
    );
  }

  return (
    <div className={className} aria-label={ariaLabel}>
      {body}
    </div>
  );
}
