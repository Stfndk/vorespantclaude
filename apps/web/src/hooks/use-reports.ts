"use client";

import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import {
  getColumnCatalogue,
  getReportPreview,
  listSavedReports,
  runReport,
} from "@/lib/reports-api";
import type {
  ReportDataset,
  ReportDefinition,
  ReportFormat,
  ReportPreview,
} from "@/types/reports";

/**
 * React Query hooks for reports.
 *
 * `useReportPreview` uses `keepPreviousData` so the right-pane table on
 * SCR-081 doesn't flash empty while the user types filters / toggles columns.
 */

export const reportsKeys = {
  all: ["reports"] as const,
  saved: () => ["reports", "saved"] as const,
  columns: (dataset: ReportDataset) => ["reports", "columns", dataset] as const,
  preview: (definitionHash: string) => ["reports", "preview", definitionHash] as const,
};

/** Saved reports list for SCR-080. */
export function useSavedReports() {
  return useQuery({
    queryKey: reportsKeys.saved(),
    queryFn: listSavedReports,
    staleTime: 30_000,
  });
}

/** Column catalogue for the builder's dataset dropdown. */
export function useColumnCatalogue(dataset: ReportDataset | null) {
  return useQuery({
    queryKey: reportsKeys.columns(dataset ?? "visits"),
    queryFn: () => getColumnCatalogue(dataset as ReportDataset),
    enabled: Boolean(dataset),
    // Column metadata changes rarely — dataset schemas are owned by the backend
    // team and rev with migrations. 15 min is plenty.
    staleTime: 15 * 60_000,
  });
}

/**
 * Live preview for the builder. `definitionHash` is a stable string form of
 * the builder state — callers compute it with a cheap JSON.stringify over the
 * fields they want to track.
 */
export function useReportPreview(
  definition: ReportDefinition | null,
  definitionHash: string,
) {
  return useQuery<ReportPreview>({
    queryKey: reportsKeys.preview(definitionHash),
    queryFn: () => getReportPreview(definition as ReportDefinition),
    enabled: Boolean(definition),
    placeholderData: keepPreviousData,
    // Preview is a backend-expensive query. 10s keeps the right pane snappy
    // during rapid edits without spamming the query planner.
    staleTime: 10_000,
  });
}

/**
 * Submit the builder definition for a full run. Invalidates the saved-reports
 * list on success so the "Senest kørt" badge updates on SCR-080.
 */
export function useRunReport() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (opts: { definition: ReportDefinition; format: ReportFormat }) =>
      runReport(opts),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: reportsKeys.saved() });
    },
  });
}
