import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type {
  ReportColumnCatalogue,
  ReportDataset,
  ReportDefinition,
  ReportFormat,
  ReportPreview,
  ReportRunHandle,
  SavedReportSummary,
} from "@/types/reports";

/**
 * Reports API client — browser-side wrapper around `/api/proxy/reports/*`.
 *
 * Mirrors the pattern established by `kpi-api.ts` and `visits-api.ts`.
 */

const datasetSchema = z.union([
  z.literal("visits"),
  z.literal("rvm-alarms"),
  z.literal("rvm-resets"),
  z.literal("units-collected"),
  z.literal("sla"),
  z.literal("finance-accruals"),
]);

const columnTypeSchema = z.union([
  z.literal("string"),
  z.literal("number"),
  z.literal("integer"),
  z.literal("date"),
  z.literal("datetime"),
  z.literal("boolean"),
]);

const savedReportSchema = z.object({
  id: z.string(),
  title: z.string(),
  description: z.string().nullable(),
  icon: z.union([
    z.literal("green"),
    z.literal("blue"),
    z.literal("orange"),
    z.literal("navy"),
    z.literal("purple"),
  ]),
  category: z.string(),
  lastRunUtc: z.string().nullable(),
  ownerUserId: z.string(),
  canEdit: z.boolean(),
});

const savedReportListSchema = z.array(savedReportSchema);

const columnSchema = z.object({
  id: z.string(),
  label: z.string(),
  type: columnTypeSchema,
  enabled: z.boolean(),
});

const columnCatalogueSchema = z.object({
  dataset: datasetSchema,
  columns: z.array(columnSchema),
});

const runHandleSchema = z.object({
  jobId: z.string(),
  estimatedSeconds: z.number().nonnegative(),
  previewUrl: z.string(),
});

const previewSchema = z.object({
  definition: z.object({
    title: z.string(),
    dataset: datasetSchema,
    columnIds: z.array(z.string()),
    filters: z.array(
      z.object({
        columnId: z.string(),
        op: z.string(),
        value: z.union([
          z.string(),
          z.number(),
          z.boolean(),
          z.array(z.string()),
          z.array(z.number()),
        ]),
      }),
    ),
    groupByColumnIds: z.array(z.string()),
    sorts: z.array(
      z.object({
        columnId: z.string(),
        direction: z.union([z.literal("asc"), z.literal("desc")]),
      }),
    ),
    defaultFormat: z.union([z.literal("csv"), z.literal("xlsx"), z.literal("pdf")]),
    scope: z.object({
      regionIds: z.array(z.string()).nullable(),
      storeIds: z.array(z.string()).nullable(),
    }),
  }),
  columnLabels: z.array(z.string()),
  rows: z.array(z.array(z.union([z.string(), z.number(), z.null()]))),
  rowCountEstimate: z.number().nonnegative(),
  truncated: z.boolean(),
});

const PROXY_BASE = "/api/proxy/reports";

/**
 * Shared fetch wrapper — same contract as `kpi-api.ts` / `visits-api.ts`.
 */
async function proxyFetch<T>(
  path: string,
  schema: z.ZodType<T>,
  init?: RequestInit,
): Promise<T> {
  let authHeader: Record<string, string> = {};
  try {
    const token = await acquireTokenThroughBridge();
    if (token) authHeader = { authorization: `Bearer ${token}` };
  } catch {
    /* bridge handles interaction via redirect */
  }

  const res = await fetch(`${PROXY_BASE}${path}`, {
    ...init,
    headers: {
      accept: "application/json",
      ...authHeader,
      ...(init?.headers ?? {}),
      ...(init?.body ? { "content-type": "application/json" } : {}),
    },
    cache: "no-store",
  });

  if (res.status === 401) {
    if (typeof window !== "undefined") {
      const here = encodeURIComponent(window.location.pathname + window.location.search);
      window.location.assign(`/login?returnUrl=${here}`);
    }
    throw new Error("session-expired");
  }

  if (!res.ok) {
    const problem = (await res.json().catch(() => ({}))) as {
      title?: string;
      status?: number;
      traceId?: string;
    };
    const msg = problem.title ?? `request-failed-${res.status}`;
    const traceSuffix = problem.traceId ? ` (trace=${problem.traceId})` : "";
    throw new Error(`${msg}${traceSuffix}`);
  }

  if (res.status === 204) return schema.parse(undefined);
  return schema.parse(await res.json());
}

/** List all reports the current viewer has access to (SCR-080). */
export async function listSavedReports(): Promise<SavedReportSummary[]> {
  return proxyFetch<SavedReportSummary[]>("/", savedReportListSchema);
}

/** Fetch the column catalogue for a given dataset (populates the builder's picker). */
export async function getColumnCatalogue(dataset: ReportDataset): Promise<ReportColumnCatalogue> {
  return proxyFetch<ReportColumnCatalogue>(
    `/datasets/${encodeURIComponent(dataset)}/columns`,
    columnCatalogueSchema,
  );
}

/**
 * Fetch a live preview (first 50 rows) for an in-progress builder definition.
 * Used by the right pane on SCR-081 — re-queried whenever the filter/column
 * set changes.
 */
export async function getReportPreview(definition: ReportDefinition): Promise<ReportPreview> {
  return proxyFetch<ReportPreview>("/preview", previewSchema, {
    method: "POST",
    body: JSON.stringify(definition),
  });
}

/**
 * Submit the builder definition for a full run. Returns a job handle the
 * client can poll at `/reports/runs/{jobId}`. The backend queues the job to
 * Service Bus and the jobs service produces the output file.
 */
export async function runReport(opts: {
  definition: ReportDefinition;
  format: ReportFormat;
}): Promise<ReportRunHandle> {
  return proxyFetch<ReportRunHandle>("/run", runHandleSchema, {
    method: "POST",
    body: JSON.stringify({ ...opts.definition, format: opts.format }),
  });
}
