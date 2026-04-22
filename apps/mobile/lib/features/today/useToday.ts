import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type { TodayPayload } from "./types";

/** Cache key for the composite Today query. */
export const TODAY_QUERY_KEY = ["today"] as const;

/**
 * Fetches the composite Today payload (next pickup + RVM status strip +
 * active cases + greeting + unread count).
 *
 * @remarks
 * Marked `refetchOnWindowFocus: true` (our QueryClient default) so that
 * returning from Entra login or biometric unlock shows fresh data
 * without the user pulling to refresh. Kept in memory for 30 s so tab
 * switches don't re-hit the API.
 */
export function useToday(): UseQueryResult<TodayPayload, Error> {
  return useQuery<TodayPayload, Error>({
    queryKey: TODAY_QUERY_KEY,
    queryFn: () => api<TodayPayload>("/api/v1/today"),
    staleTime: 30_000,
  });
}
