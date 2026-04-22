import {
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationResult,
  type UseQueryResult,
} from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type {
  AlarmDetail,
  AlarmFilter,
  AlarmListItem,
  NewCaseDraft,
  NewCaseResponse,
  RemoteResetRequest,
  RemoteResetResponse,
} from "./types";
import { TODAY_QUERY_KEY } from "@/lib/features/today/useToday";

/** Stable cache keys — keep the tuple shape so invalidation can be surgical. */
export const alarmsKeys = {
  all: ["alarms"] as const,
  list: (filter: AlarmFilter) => ["alarms", "list", filter] as const,
  detail: (id: string) => ["alarms", "detail", id] as const,
};

/** Paged alarm list. Server returns already-grouped-by-day sections for us. */
export interface AlarmListPayload {
  readonly counts: {
    readonly open: number;
    readonly resolvedToday: number;
    readonly mine: number;
  };
  readonly groups: readonly {
    readonly label: string;
    readonly items: readonly AlarmListItem[];
  }[];
}

export function useAlarms(filter: AlarmFilter): UseQueryResult<AlarmListPayload, Error> {
  return useQuery<AlarmListPayload, Error>({
    queryKey: alarmsKeys.list(filter),
    queryFn: () => api<AlarmListPayload>(`/api/v1/alarms?filter=${filter}`),
    staleTime: 15_000,
  });
}

export function useAlarm(id: string | undefined): UseQueryResult<AlarmDetail, Error> {
  return useQuery<AlarmDetail, Error>({
    queryKey: alarmsKeys.detail(id ?? "missing"),
    queryFn: () => api<AlarmDetail>(`/api/v1/alarms/${id}`),
    enabled: Boolean(id),
    staleTime: 5_000,
  });
}

/**
 * Remote-reset an RVM from a P1/P2 alarm. After a successful reset the
 * alarm's timeline and the Today dashboard are invalidated so the user
 * sees the new state without a refresh gesture.
 *
 * @remarks
 * GAP-003 quota enforcement lives on the server — the client only prevents
 * the prompt when `canRemoteReset === false`. A 429 from the API is mapped
 * to a user-facing "quota exceeded" toast by the caller.
 */
export function useRemoteReset(
  alarmId: string,
): UseMutationResult<RemoteResetResponse, Error, RemoteResetRequest> {
  const qc = useQueryClient();
  return useMutation<RemoteResetResponse, Error, RemoteResetRequest>({
    mutationFn: (body) =>
      api<RemoteResetResponse>(`/api/v1/alarms/${alarmId}/remote-reset`, {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: alarmsKeys.detail(alarmId) });
      void qc.invalidateQueries({ queryKey: alarmsKeys.all });
      void qc.invalidateQueries({ queryKey: TODAY_QUERY_KEY });
    },
  });
}

/**
 * Create a new service case for an RVM. On success we invalidate the alarm
 * list + Today because the new case appears in the "Open cases" rail.
 */
export function useCreateServiceCase(): UseMutationResult<
  NewCaseResponse,
  Error,
  NewCaseDraft
> {
  const qc = useQueryClient();
  return useMutation<NewCaseResponse, Error, NewCaseDraft>({
    mutationFn: (body) =>
      api<NewCaseResponse>("/api/v1/service-cases", {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: alarmsKeys.all });
      void qc.invalidateQueries({ queryKey: TODAY_QUERY_KEY });
    },
  });
}
