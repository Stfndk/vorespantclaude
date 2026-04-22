/**
 * KPI & Insights — shared type definitions.
 *
 * Mirrors `Vorespant.Application.Kpi.Dtos` on the .NET side. The shapes here
 * are what the Next.js BFF sees via `/api/proxy/kpi/*` and what the React
 * Query hooks hand to components.
 *
 * Any change to a field here must land alongside the matching C# record —
 * the Zod schema in `lib/kpi-api.ts` validates every response and surfaces
 * drift at the browser boundary.
 */

/**
 * Vocabulary of metric identifiers the KPI module exposes. Keeping these as a
 * union (rather than free strings) lets the router type-check `/regional/kpi/[metric]`
 * slugs and lets chart code switch on a closed set.
 */
export type KpiMetricId =
  | "uptime"
  | "units-collected"
  | "sla-compliance"
  | "open-cases"
  | "container-fill"
  | "reset-count";

/** Direction of the period-on-period delta; drives the up/down arrow + colour. */
export type KpiDeltaDirection = "up" | "down" | "flat";

/** The canonical time windows the dashboard supports. */
export type KpiRange = "7d" | "4w" | "12w" | "6m" | "12m";

/**
 * A single data point in a time series.
 *
 * `bucketStartUtc` is always the start of the bucket (day, week, or month —
 * caller decides from the enclosing series). `value` is the aggregated number
 * for that bucket in the metric's native units.
 */
export interface KpiDataPoint {
  bucketStartUtc: string;
  value: number;
}

/** One full metric card on SCR-040. */
export interface KpiCard {
  metric: KpiMetricId;
  /** Danish label for the card (e.g. "Oppetid"). */
  label: string;
  /** Short unit suffix ("%", "k", ""). Rendered muted next to the value. */
  unit: string;
  /** Current value for the selected range. */
  value: number;
  /**
   * Percentage change vs. the previous equivalent period.
   * `0` means "flat"; the sign decides the arrow direction.
   */
  deltaPercent: number;
  /** Pre-computed direction so the client doesn't have to re-derive it. */
  direction: KpiDeltaDirection;
  /** Target/goal for the metric (if one is configured). */
  target: number | null;
  /** Sparkline points (short history) for the mini-chart on the card. */
  sparkline: readonly KpiDataPoint[];
}

/** SCR-040 payload — dashboard-wide. */
export interface KpiDashboard {
  storeId: string;
  storeName: string;
  range: KpiRange;
  generatedAtUtc: string;
  cards: readonly KpiCard[];
  /** Daily collection bar chart — shown in the "Daglig indsamling" panel. */
  dailyCollection: readonly KpiDataPoint[];
  /**
   * Headline insight strings (Danish) rendered in the right-hand rail on SCR-040.
   * The backend pre-localises these so the client only picks a severity icon.
   */
  insights: readonly KpiInsight[];
}

/** Pre-computed narrative insight for the right-rail of SCR-040. */
export interface KpiInsight {
  id: string;
  severity: "good" | "warn" | "info";
  /** Pre-localised Danish text. May contain bold markers via `**…**`. */
  text: string;
}

/** SCR-041 payload — drilldown for a single metric. */
export interface KpiTrend {
  storeId: string;
  storeName: string;
  metric: KpiMetricId;
  label: string;
  unit: string;
  range: KpiRange;
  averageValue: number;
  deltaPercent: number;
  direction: KpiDeltaDirection;
  target: number | null;
  /** Full-resolution series for the chart. */
  series: readonly KpiDataPoint[];
  /** Secondary series (same metric, previous period) for comparison. */
  previousSeries: readonly KpiDataPoint[];
  /** Aux KPI boxes shown above the chart (min / max / target hit-rate). */
  aux: readonly { label: string; value: string }[];
  /** Related incidents / alarms explaining dips — rendered in the bottom table. */
  incidents: readonly KpiIncidentRow[];
}

/** One row in the incidents table on SCR-041. */
export interface KpiIncidentRow {
  id: string;
  startedAtUtc: string;
  severity: "P1" | "P2" | "P3";
  rvmId: string | null;
  /** Minutes between alarm raised and resolved; null = still open. */
  durationMinutes: number | null;
  /** Pre-localised Danish summary. */
  summary: string;
}

/** SCR-070 payload — region overview. One row per store in the region. */
export interface RegionOverview {
  regionId: string;
  regionName: string;
  range: KpiRange;
  generatedAtUtc: string;
  storeRows: readonly RegionStoreRow[];
  /** Aggregated top-of-page KPI cards (same shape as dashboard cards). */
  summary: readonly KpiCard[];
  /** Ordered list of open escalations in the region — shown on right rail. */
  escalations: readonly RegionEscalation[];
}

/** Per-store row inside {@link RegionOverview}. */
export interface RegionStoreRow {
  storeId: string;
  storeName: string;
  cityName: string | null;
  /** Uptime % in the active range. */
  uptime: number;
  /** SLA compliance % — bucketed into green/amber/red on render. */
  slaCompliance: number;
  /** Units collected in the active range. */
  unitsCollected: number;
  openCases: number;
  /** Soft-delete / inactive stores still appear but are dimmed. */
  active: boolean;
}

/** One escalation row for the region's right-rail list. */
export interface RegionEscalation {
  id: string;
  storeId: string;
  storeName: string;
  severity: "P1" | "P2" | "P3";
  openedAtUtc: string;
  /** Pre-localised Danish summary. */
  summary: string;
}

/** SCR-071 payload — store compare. The API returns up to 10 stores side by side. */
export interface StoreCompareResponse {
  range: KpiRange;
  generatedAtUtc: string;
  /** Metrics are the columns. Ordered left-to-right on the page. */
  metrics: readonly KpiMetricId[];
  rows: readonly StoreCompareRow[];
}

/** One row in the compare table — one store, multiple metric cells. */
export interface StoreCompareRow {
  storeId: string;
  storeName: string;
  regionName: string | null;
  /**
   * Keyed by {@link KpiMetricId}. The frontend renders `null` as an em-dash
   * rather than 0 — 0 is a valid value for several metrics.
   */
  values: Readonly<Record<string, number | null>>;
}
