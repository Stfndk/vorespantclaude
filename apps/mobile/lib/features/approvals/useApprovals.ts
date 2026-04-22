/**
 * React Query hooks for the approvals queue (GAP-004). The queue feeds
 * SCR-060 (inbox) and SCR-061 (detail + decision).
 */

import {
  useMutation,
  useQuery,
  useQueryClient,
  type UseMutationResult,
  type UseQueryResult,
} from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import { TODAY_QUERY_KEY } from "@/lib/features/today/useToday";
import type {
  ApprovalDecisionPayload,
  ApprovalDecisionResponse,
  ApprovalDetail,
  ApprovalListPayload,
  ApprovalStatus,
} from "./types";

export type ApprovalFilter = "pending" | "decided" | "all";

/** Cache key factory. */
export const approvalsKeys = {
  all: ["approvals"] as const,
  list: (filter: ApprovalFilter) => ["approvals", "list", filter] as const,
  detail: (id: string) => ["approvals", "detail", id] as const,
};

export function useApprovals(
  filter: ApprovalFilter = "pending",
): UseQueryResult<ApprovalListPayload, Error> {
  return useQuery<ApprovalListPayload, Error>({
    queryKey: approvalsKeys.list(filter),
    queryFn: () =>
      api<ApprovalListPayload>(`/api/v1/approvals?filter=${filter}`),
    // The area manager uses this screen as their work surface; 15 s of
    // staleness is fine and cuts back-end load significantly when they
    // bounce between list and detail.
    staleTime: 15_000,
  });
}

export function useApproval(
  id: string | undefined,
): UseQueryResult<ApprovalDetail, Error> {
  return useQuery<ApprovalDetail, Error>({
    queryKey: approvalsKeys.detail(id ?? "missing"),
    queryFn: () => api<ApprovalDetail>(`/api/v1/approvals/${id}`),
    enabled: Boolean(id),
    staleTime: 10_000,
  });
}

/**
 * Approve or reject the visit. A successful decision invalidates all
 * approval queries plus the Today dashboard because the driver's case row
 * and the manager's counts both move.
 *
 * @param id GUID of the approval record.
 */
export function useDecide(
  id: string,
): UseMutationResult<ApprovalDecisionResponse, Error, ApprovalDecisionPayload> {
  const qc = useQueryClient();
  return useMutation<ApprovalDecisionResponse, Error, ApprovalDecisionPayload>({
    mutationFn: (body) =>
      api<ApprovalDecisionResponse>(`/api/v1/approvals/${id}/decision`, {
        method: "POST",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: (res) => {
      // Patch the detail cache in place so the UI flips instantly.
      qc.setQueryData<ApprovalDetail>(approvalsKeys.detail(id), (prev) =>
        prev ? { ...prev, status: res.status } : prev,
      );
      void qc.invalidateQueries({ queryKey: approvalsKeys.all });
      void qc.invalidateQueries({ queryKey: TODAY_QUERY_KEY });
    },
  });
}

/**
 * Format a signed percent delta for compact display in list rows. Uses the
 * Unicode minus (U+2212) for negatives — the visual weight matches the plus
 * glyph better than ASCII "-".
 */
export function formatVariance(percent: number): string {
  if (!Number.isFinite(percent) || percent === 0) return "±0,0 %";
  const sign = percent > 0 ? "+" : "\u2212";
  const abs = Math.abs(percent).toFixed(1).replace(".", ",");
  return `${sign}${abs} %`;
}

/** Badge colour key consumed by SCR-060/061. Purely cosmetic. */
export function statusTone(status: ApprovalStatus): "warning" | "success" | "danger" | "muted" {
  switch (status) {
    case "pending":
      return "warning";
    case "approved":
      return "success";
    case "rejected":
      return "danger";
    case "expired":
      return "muted";
  }
}
