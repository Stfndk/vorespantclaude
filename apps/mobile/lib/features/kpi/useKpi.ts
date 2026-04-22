import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { StoreKpisDto } from "./types";

export const kpiKeys = {
  all: ["kpi"] as const,
  store: (storeId: string, from: string, to: string) =>
    ["kpi", "store", storeId, from, to] as const,
};

/**
 * Fetch the daily KPI series for a single store across a date window.
 *
 * The server zero-fills missing days so charts can just iterate the
 * `dailySeries` array without dealing with gaps.
 *
 * @param storeId GUID of the store to read.
 * @param from ISO date (inclusive).
 * @param to ISO date (inclusive).
 */
export function useStoreKpis(
  storeId: string | undefined,
  from: string,
  to: string,
): UseQueryResult<StoreKpisDto, Error> {
  return useQuery<StoreKpisDto, Error>({
    queryKey: kpiKeys.store(storeId ?? "missing", from, to),
    queryFn: () =>
      api<StoreKpisDto>(
        `/api/v1/kpi/store/${storeId}?from=${from}&to=${to}`,
      ),
    enabled: Boolean(storeId),
    staleTime: 5 * 60_000,
  });
}
