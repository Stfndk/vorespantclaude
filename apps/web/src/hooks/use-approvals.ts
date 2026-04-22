"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { ApprovalItem, ApprovalListPage } from "@/types/approvals";
import {
  approveApproval,
  fetchPendingApprovals,
  rejectApproval,
  withdrawApproval,
} from "@/lib/approvals-api";

/**
 * React Query wiring for the approvals surface (SCR-060 + SCR-061, JRN-007).
 *
 * One read hook — `usePendingApprovals` — feeds both the inbox list and the
 * detail screen (the detail looks the row up by id inside the cached page,
 * avoiding a second request when the user drills in from the list).
 *
 * Three write hooks — `useApproveApproval`, `useRejectApproval`,
 * `useWithdrawApproval` — share the same optimistic pattern as
 * `use-notifications.ts`:
 *   1. Snapshot the pending-list cache.
 *   2. Remove the decided row immediately and decrement `summary.pendingCount`.
 *   3. POST the decision; on failure restore the snapshot; on success invalidate.
 *
 * The UX goal is that clicking "Godkend" feels instant — the row slides out of
 * the queue before the round-trip completes. GAP-001 approvals flow through
 * the same mutations; the ±10% banner is rendered by the detail page, not here.
 */

/** Query keys grouped so `invalidateQueries({ queryKey: approvalsKeys.all })` wipes the namespace. */
export const approvalsKeys = {
  all: ["approvals"] as const,
  pending: (limit: number) => ["approvals", "pending", limit] as const,
};

/**
 * Pending approvals list for the caller. Defaults to `limit=50` to match the
 * backend default and to keep the list comfortably under the 100-row server cap.
 */
export function usePendingApprovals(limit = 50) {
  return useQuery({
    queryKey: approvalsKeys.pending(limit),
    queryFn: () => fetchPendingApprovals(limit),
    // 20s staleTime is a compromise: short enough that a second approver
    // sees a stale row disappear quickly, long enough that tab-switching
    // doesn't hammer the endpoint.
    staleTime: 20_000,
    refetchOnWindowFocus: true,
  });
}

/**
 * Arguments accepted by every decision mutation. `note` is optional for
 * `approve` and `withdraw`, strongly recommended for `reject` — the UI
 * enforces that at the form layer, not here.
 */
export interface ApprovalDecisionInput {
  id: string;
  note?: string;
}

type PendingCache = ApprovalListPage | undefined;

/**
 * Build the shared onMutate/onError/onSettled handlers for all three
 * decisions. The only thing that changes between approve/reject/withdraw is
 * the mutation function itself — the cache bookkeeping is identical.
 */
function buildOptimisticDecisionHandlers(
  qc: ReturnType<typeof useQueryClient>,
) {
  return {
    async onMutate(vars: ApprovalDecisionInput) {
      await qc.cancelQueries({ queryKey: approvalsKeys.all });
      const snapshots = qc.getQueriesData<PendingCache>({
        queryKey: ["approvals", "pending"],
      });

      // Drop the decided row from every cached limit variant. We touch the
      // summary counter too so the header count ticks down instantly; the
      // server's response will reconcile any drift at settle time.
      qc.setQueriesData<PendingCache>(
        { queryKey: ["approvals", "pending"] },
        (old) => {
          if (!old) return old;
          const items = old.items.filter((item) => item.id !== vars.id);
          const removed = old.items.length - items.length;
          return {
            ...old,
            items,
            summary: {
              ...old.summary,
              pendingCount: Math.max(0, old.summary.pendingCount - removed),
            },
          };
        },
      );

      return { snapshots };
    },
    onError(_err: unknown, _vars: ApprovalDecisionInput, ctx?: { snapshots: [readonly unknown[], PendingCache][] }) {
      if (!ctx) return;
      for (const [key, data] of ctx.snapshots) qc.setQueryData(key, data);
    },
    onSettled() {
      qc.invalidateQueries({ queryKey: approvalsKeys.all });
    },
  };
}

/**
 * Approve a pending approval. The POST body contains the optional `note`
 * already wrapped by `approveApproval` in the API client.
 */
export function useApproveApproval() {
  const qc = useQueryClient();
  const handlers = buildOptimisticDecisionHandlers(qc);
  return useMutation<ApprovalItem, Error, ApprovalDecisionInput, { snapshots: [readonly unknown[], PendingCache][] }>({
    mutationFn: ({ id, note }) => approveApproval(id, note),
    ...handlers,
  });
}

/** Reject a pending approval. Note is strongly recommended but server-optional. */
export function useRejectApproval() {
  const qc = useQueryClient();
  const handlers = buildOptimisticDecisionHandlers(qc);
  return useMutation<ApprovalItem, Error, ApprovalDecisionInput, { snapshots: [readonly unknown[], PendingCache][] }>({
    mutationFn: ({ id, note }) => rejectApproval(id, note),
    ...handlers,
  });
}

/**
 * Withdraw a pending approval. Server-side scoped to the original raiser —
 * attempts by someone else come back as 403 ProblemDetails and surface as a
 * toast.
 */
export function useWithdrawApproval() {
  const qc = useQueryClient();
  const handlers = buildOptimisticDecisionHandlers(qc);
  return useMutation<ApprovalItem, Error, ApprovalDecisionInput, { snapshots: [readonly unknown[], PendingCache][] }>({
    mutationFn: ({ id, note }) => withdrawApproval(id, note),
    ...handlers,
  });
}

/**
 * Helper: pluck a single approval out of the pending-list cache by id.
 * Detail pages call this instead of issuing a second request — the backend
 * has no `/approvals/{id}` GET (by design; the list already carries everything).
 *
 * Returns `undefined` when the cache is cold or the id isn't on the first
 * page; detail pages fall back to triggering a fresh `usePendingApprovals`
 * query in that case.
 */
export function findApprovalInCache(
  qc: ReturnType<typeof useQueryClient>,
  id: string,
): ApprovalItem | undefined {
  const caches = qc.getQueriesData<ApprovalListPage>({
    queryKey: ["approvals", "pending"],
  });
  for (const [, data] of caches) {
    if (!data) continue;
    const hit = data.items.find((item) => item.id === id);
    if (hit) return hit;
  }
  return undefined;
}
