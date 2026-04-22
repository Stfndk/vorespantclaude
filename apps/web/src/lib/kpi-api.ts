import { z } from "zod";
import { acquireTokenThroughBridge } from "@/lib/auth/token-bridge";
import type {
  KpiDashboard,
  KpiRange,
  KpiTrend,
  RegionOverview,
  StoreCompareResponse,
} from "@/types/kpi";

/**
 * KPI API client — browser-side wrapper around `/api/proxy/kpi/*`.
 *
 * Mirrors the conventions set by `visits-api.ts`:
 *   - Zod-validates every response so C#/TS drift is caught at the edge.
 *   - Stamps the MSAL access token via the token bridge.
 *   - 401 → redirects to `/login?returnUrl=...` with the current path preserved.
 *
 * Hooks in `src/hooks/use-kpi.ts` are the only code that should call these
 * functions — going through the hooks keeps query keys and invalidation
 * patterns consistent.
 */

const dataPointSchema = z.object({
  bucketStartUtc: z.string(),
  value: z.number(),
});

const deltaDirectionSchema = z.union([
  z.literal("up"),
  z.literal("down"),
  z.literal("flat"),
]);

const metricIdSchema = z.union([
  z.literal("uptime"),
  z.literal("units-collected"),
  z.literal("sla-compliance"),
  z.literal("open-cases"),
  z.literal("container-fill"),
  z.literal("reset-count"),
]);

const kpiCardSchema = z.object({
  metric: metricIdSchema,
  label: z.string(),
  unit: z.string(),
  value: z.number(),
  deltaPercent: z.number(),
  direction: deltaDirectionSchema,
  target: z.number().nullable(),
  sparkline: z.array(dataPointSchema),
});

const insightSchema = z.object({
  id: z.string(),
  severity: z.union([z.literal("good"), z.literal("warn"), z.literal("info")]),
  text: z.string(),
});

const dashboardSchema = z.object({
  storeId: z.string().uuid(),
  storeName: z.string(),
  range: z.string(),
  generatedAtUtc: z.string(),
  cards: z.array(kpiCardSchema),
  dailyCollection: z.array(dataPointSchema),
  insights: z.array(insightSchema),
});

const trendIncidentSchema = z.object({
  id: z.string(),
  startedAtUtc: z.string(),
  severity: z.union([z.literal("P1"), z.literal("P2"), z.literal("P3")]),
  rvmId: z.string().nullable(),
  durationMinutes: z.number().nullable(),
  summary: z.string(),
});

const trendSchema = z.object({
  storeId: z.string().uuid(),
  storeName: z.string(),
  metric: metricIdSchema,
  label: z.string(),
  unit: z.string(),
  range: z.string(),
  averageValue: z.number(),
  deltaPercent: z.number(),
  direction: deltaDirectionSchema,
  target: z.number().nullable(),
  series: z.array(dataPointSchema),
  previousSeries: z.array(dataPointSchema),
  aux: z.array(z.object({ label: z.string(), value: z.string() })),
  incidents: z.array(trendIncidentSchema),
});

const regionStoreRowSchema = z.object({
  storeId: z.string().uuid(),
  storeName: z.string(),
  cityName: z.string().nullable(),
  uptime: z.number(),
  slaCompliance: z.number(),
  unitsCollected: z.number(),
  openCases: z.number().int().nonnegative(),
  active: z.boolean(),
});

const regionEscalationSchema = z.object({
  id: z.string(),
  storeId: z.string().uuid(),
  storeName: z.string(),
  severity: z.union([z.literal("P1"), z.literal("P2"), z.literal("P3")]),
  openedAtUtc: z.string(),
  summary: z.string(),
});

const regionOverviewSchema = z.object({
  regionId: z.string(),
  regionName: z.string(),
  range: z.string(),
  generatedAtUtc: z.string(),
  storeRows: z.array(regionStoreRowSchema),
  summary: z.array(kpiCardSchema),
  escalations: z.array(regionEscalationSchema),
});

const compareRowSchema = z.object({
  storeId: z.string().uuid(),
  storeName: z.string(),
  regionName: z.string().nullable(),
  values: z.record(z.string(), z.number().nullable()),
});

const compareSchema = z.object({
  range: z.string(),
  generatedAtUtc: z.string(),
  metrics: z.array(metricIdSchema),
  rows: z.array(compareRowSchema),
});

const PROXY_BASE = "/api/proxy/kpi";

/**
 * Shared fetch wrapper. Applies auth, accept, 401 → login redirect, and Zod
 * parsing of the success body. Identical in shape to the one in `visits-api.ts`
 * — duplicated rather than extracted while the set of stores is small enough
 * that premature factoring would hurt clarity.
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
    // token-bridge surfaces interaction-required via redirect; any other error
    // will land below as a request failure.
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

  return schema.parse(await res.json());
}

/**
 * Fetch the KPI dashboard payload for SCR-040.
 *
 * @param storeId the owning store.
 * @param range   one of the canonical time windows.
 */
export async function getKpiDashboard(opts: {
  storeId: string;
  range: KpiRange;
}): Promise<KpiDashboard> {
  const params = new URLSearchParams({ storeId: opts.storeId, range: opts.range });
  return proxyFetch<KpiDashboard>(`/dashboard?${params.toString()}`, dashboardSchema);
}

/**
 * Fetch the metric-specific trend payload for SCR-041. Includes the
 * previous-period series and related incident rows.
 */
export async function getKpiTrend(opts: {
  storeId: string;
  metric: string;
  range: KpiRange;
}): Promise<KpiTrend> {
  const params = new URLSearchParams({
    storeId: opts.storeId,
    metric: opts.metric,
    range: opts.range,
  });
  return proxyFetch<KpiTrend>(`/trend?${params.toString()}`, trendSchema);
}

/**
 * Fetch the SCR-070 region-overview payload. `regionId` is optional — the
 * backend infers it from the caller's claims when omitted (a Distriktchef
 * has exactly one region anyway).
 */
export async function getRegionOverview(opts: {
  regionId?: string;
  range: KpiRange;
}): Promise<RegionOverview> {
  const params = new URLSearchParams({ range: opts.range });
  if (opts.regionId) params.set("regionId", opts.regionId);
  return proxyFetch<RegionOverview>(`/region?${params.toString()}`, regionOverviewSchema);
}

/**
 * Fetch the SCR-071 compare payload. Up to 10 stores can be compared at once
 * — the API refuses more to keep the response size predictable.
 */
export async function getStoreCompare(opts: {
  storeIds: readonly string[];
  range: KpiRange;
}): Promise<StoreCompareResponse> {
  if (opts.storeIds.length === 0) {
    throw new Error("store-compare-requires-at-least-one-store");
  }
  if (opts.storeIds.length > 10) {
    throw new Error("store-compare-max-ten");
  }
  const params = new URLSearchParams({ range: opts.range });
  for (const id of opts.storeIds) params.append("storeId", id);
  return proxyFetch<StoreCompareResponse>(`/compare?${params.toString()}`, compareSchema);
}
