"use client";

import { useQuery } from "@tanstack/react-query";
import {
  getKpiDashboard,
  getKpiTrend,
  getRegionOverview,
  getStoreCompare,
} from "@/lib/kpi-api";
import type { KpiRange } from "@/types/kpi";

/**
 * React Query hooks for the KPI, region overview, and store compare surfaces.
 *
 * Caching strategy:
 *   - Dashboard + trend → 2 min staleTime. The numbers don't shift minute-to-minute
 *     and the underlying materialised views refresh every 15 min on the backend.
 *   - Region overview → 60 s — open-cases + escalations move more quickly.
 *   - Store compare → 2 min; the combo of selected stores is cache-keyed as a
 *     sorted, comma-joined string so tab-switching between compare sets is cheap.
 */

export const kpiKeys = {
  all: ["kpi"] as const,
  dashboard: (storeId: string, range: KpiRange) =>
    ["kpi", "dashboard", storeId, range] as const,
  trend: (storeId: string, metric: string, range: KpiRange) =>
    ["kpi", "trend", storeId, metric, range] as const,
  region: (regionId: string | null, range: KpiRange) =>
    ["kpi", "region", regionId ?? "self", range] as const,
  compare: (storeIds: readonly string[], range: KpiRange) =>
    ["kpi", "compare", [...storeIds].sort().join(","), range] as const,
};

/**
 * Dashboard payload for SCR-040. Disabled until `storeId` is known (otherwise
 * we'd fire a request for the empty string the moment the page mounts).
 */
export function useKpiDashboard(storeId: string | null, range: KpiRange) {
  return useQuery({
    queryKey: kpiKeys.dashboard(storeId ?? "", range),
    queryFn: () => getKpiDashboard({ storeId: storeId as string, range }),
    enabled: Boolean(storeId),
    staleTime: 120_000,
  });
}

/** Metric-specific trend for SCR-041. */
export function useKpiTrend(opts: {
  storeId: string | null;
  metric: string | null;
  range: KpiRange;
}) {
  return useQuery({
    queryKey: kpiKeys.trend(opts.storeId ?? "", opts.metric ?? "", opts.range),
    queryFn: () =>
      getKpiTrend({
        storeId: opts.storeId as string,
        metric: opts.metric as string,
        range: opts.range,
      }),
    enabled: Boolean(opts.storeId && opts.metric),
    staleTime: 120_000,
  });
}

/**
 * Region overview for SCR-070. `regionId` is optional: when null, the backend
 * infers the single region a Distriktchef owns from the caller's claims.
 */
export function useRegionOverview(regionId: string | null, range: KpiRange) {
  return useQuery({
    queryKey: kpiKeys.region(regionId, range),
    queryFn: () => getRegionOverview({ regionId: regionId ?? undefined, range }),
    staleTime: 60_000,
  });
}

/**
 * Store compare for SCR-071. Enabled only when ≥ 2 store ids are supplied —
 * comparing a single store is pointless and the API refuses it anyway.
 */
export function useStoreCompare(storeIds: readonly string[], range: KpiRange) {
  return useQuery({
    queryKey: kpiKeys.compare(storeIds, range),
    queryFn: () => getStoreCompare({ storeIds, range }),
    enabled: storeIds.length >= 2,
    staleTime: 120_000,
  });
}
