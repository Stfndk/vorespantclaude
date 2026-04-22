import {
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationResult,
  type UseQueryResult,
} from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type {
  CountsPayload,
  PickupDetail,
  SignOffRequest,
  SignOffResponse,
} from "./types";
import { TODAY_QUERY_KEY } from "@/lib/features/today/useToday";

export const pickupsKeys = {
  all: ["pickups"] as const,
  detail: (id: string) => ["pickups", "detail", id] as const,
  counts: (id: string) => ["pickups", "counts", id] as const,
};

export function usePickup(
  id: string | undefined,
): UseQueryResult<PickupDetail, Error> {
  return useQuery<PickupDetail, Error>({
    queryKey: pickupsKeys.detail(id ?? "missing"),
    queryFn: () => api<PickupDetail>(`/api/v1/pickups/${id}`),
    enabled: Boolean(id),
    staleTime: 10_000,
  });
}

/**
 * Fetches the in-progress count sheet for a pickup. Counts are auto-saved
 * by `useSaveCounts` so the user can resume even if the app is killed.
 */
export function usePickupCounts(
  id: string | undefined,
): UseQueryResult<CountsPayload, Error> {
  return useQuery<CountsPayload, Error>({
    queryKey: pickupsKeys.counts(id ?? "missing"),
    queryFn: () => api<CountsPayload>(`/api/v1/pickups/${id}/counts`),
    enabled: Boolean(id),
    staleTime: 30_000,
  });
}

export function useSaveCounts(
  pickupId: string,
): UseMutationResult<CountsPayload, Error, CountsPayload> {
  const qc = useQueryClient();
  return useMutation<CountsPayload, Error, CountsPayload>({
    mutationFn: (body) =>
      api<CountsPayload>(`/api/v1/pickups/${pickupId}/counts`, {
        method: "PUT",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: (res) => {
      qc.setQueryData(pickupsKeys.counts(pickupId), res);
    },
  });
}

export function useSignOff(): UseMutationResult<
  SignOffResponse,
  Error,
  SignOffRequest
> {
  const qc = useQueryClient();
  return useMutation<SignOffResponse, Error, SignOffRequest>({
    mutationFn: (body) =>
      api<SignOffResponse>(`/api/v1/pickups/${body.pickupId}/sign-off`, {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: (_res, variables) => {
      void qc.invalidateQueries({ queryKey: pickupsKeys.detail(variables.pickupId) });
      void qc.invalidateQueries({ queryKey: TODAY_QUERY_KEY });
    },
  });
}
