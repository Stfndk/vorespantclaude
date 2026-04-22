/**
 * Reports — shared type definitions.
 *
 * Mirrors `Vorespant.Application.Reports.Dtos`. The Reports builder (SCR-081)
 * constructs an instance of {@link ReportDefinition} and POSTs it to the
 * backend. The Reports landing (SCR-080) lists {@link SavedReportSummary}.
 */

/**
 * Output formats the backend can render into. The UI exposes all three as
 * radio options; the backend validates the choice on job submission.
 */
export type ReportFormat = "csv" | "xlsx" | "pdf";

/** Shape of a saved report entry on the SCR-080 landing grid. */
export interface SavedReportSummary {
  id: string;
  /** User-given title. */
  title: string;
  /** Short human description (Danish). */
  description: string | null;
  /** Icon key: maps to the five coloured tile variants on the design. */
  icon: "green" | "blue" | "orange" | "navy" | "purple";
  /** Category label for grouping (Danish). */
  category: string;
  /** ISO timestamp the report was last run. null = never run. */
  lastRunUtc: string | null;
  /** Who owns the saved report. */
  ownerUserId: string;
  /** Whether the viewer is allowed to edit the definition. */
  canEdit: boolean;
}

/**
 * Available data sources for the builder. Each maps to a different SQL view
 * on the backend; columns available to select depend on the chosen dataset.
 */
export type ReportDataset =
  | "visits"
  | "rvm-alarms"
  | "rvm-resets"
  | "units-collected"
  | "sla"
  | "finance-accruals";

/** One column choice in the builder. Non-technical label shown to users. */
export interface ReportColumn {
  /** Stable technical id — matches the backend column name. */
  id: string;
  /** Danish label rendered in the column picker + output header. */
  label: string;
  /** Data type drives right/left alignment and export number formatting. */
  type: "string" | "number" | "integer" | "date" | "datetime" | "boolean";
  /** Whether selecting this column is permitted for the current viewer's scope. */
  enabled: boolean;
}

/** Group of columns returned by the builder's dataset-columns endpoint. */
export interface ReportColumnCatalogue {
  dataset: ReportDataset;
  columns: readonly ReportColumn[];
}

/** Filter operator options. Kept small — the backend validates. */
export type ReportFilterOp =
  | "equals"
  | "not-equals"
  | "in"
  | "between"
  | "greater-than"
  | "less-than";

/** Single filter clause on the builder's left panel. */
export interface ReportFilter {
  columnId: string;
  op: ReportFilterOp;
  /** Raw value; the backend casts it according to the column's type. */
  value: string | number | boolean | readonly string[] | readonly number[];
}

/**
 * The full builder definition — everything needed to re-render the report.
 * Saved verbatim to the database when the user clicks "Gem".
 */
export interface ReportDefinition {
  id: string | null;
  title: string;
  dataset: ReportDataset;
  /** Ordered — drives output column order. */
  columnIds: readonly string[];
  filters: readonly ReportFilter[];
  /** Optional grouping (only for aggregate-style reports). */
  groupByColumnIds: readonly string[];
  /** Sort order: top sort applied first. */
  sorts: readonly ReportSort[];
  /** Default format when the user clicks "Kør rapport". */
  defaultFormat: ReportFormat;
  /** Scope filter — which stores/regions the report is constrained to. */
  scope: ReportScope;
}

/** One sort clause. */
export interface ReportSort {
  columnId: string;
  direction: "asc" | "desc";
}

/**
 * Scope limits — the backend enforces these authoritatively. The UI hides
 * things outside the viewer's scope; the API refuses them even if the UI
 * was tampered with.
 */
export interface ReportScope {
  /** null = all regions visible to the viewer. */
  regionIds: readonly string[] | null;
  /** null = all stores inside the chosen regions. */
  storeIds: readonly string[] | null;
}

/** Response from POST /reports/run — a job id to poll + an estimated ETA. */
export interface ReportRunHandle {
  jobId: string;
  estimatedSeconds: number;
  /** URL to GET the preview payload (first 50 rows) immediately. */
  previewUrl: string;
}

/** Live preview payload rendered in the right pane on SCR-081. */
export interface ReportPreview {
  definition: Omit<ReportDefinition, "id">;
  columnLabels: readonly string[];
  /** Up to 50 rows — backend truncates with `truncated: true`. */
  rows: readonly (readonly (string | number | null)[])[];
  rowCountEstimate: number;
  truncated: boolean;
}
