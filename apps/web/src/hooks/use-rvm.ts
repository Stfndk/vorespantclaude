"use client";

import {
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import {
  confirmReset,
  createServiceCase,
  getRvmStatus,
  getServiceCase,
  listAlarms,
  listOpenCases,
  listResetHistory,
} from "@/lib/rvm-api";
import type {
  ConfirmResetBody,
  CreateServiceCaseBody,
  RvmReset,
  ServiceCase,
} from "@/types/rvm";

/**
 * React Query hooks for the RVM + service-case surface.
 *
 * Read hooks: `useRvmAlarms`, `useRvmStatus`, `useResetHistory`,
 * `useOpenCases`, `useServiceCase`.
 *
 * Mutation hooks: `useConfirmReset`, `useCreateServiceCase`. Both
 * invalidate the relevant lists on settle. `useConfirmReset` carries
 * an additional contract: when the server responds 429 with
 * `errorCode: rvm_quota_exceeded`, the `rvm-api` layer throws an Error
 * whose `.message` is that code — the caller can `.catch` on the code
 * and route the user to the "new service case" form without parsing
 * JSON. See `/store/alarms/[id]` where this is consumed.
 */

/** All query keys in one place so invalidation is unambiguous. */
export const rvmKeys = {
  all: ["rvm"] as const,
  alarms: (storeId: string, take: number) =>
    ["rvm", "alarms", storeId, take] as const,
  status: (storeId: string, serial: string) =>
    ["rvm", "status", storeId, serial] as const,
  resets: (storeId: string, windowDays: number) =>
    ["rvm", "resets", storeId, windowDays] as const,
  openCases: (storeId: string) => ["rvm", "cases", "open", storeId] as const,
  caseById: (id: string) => ["rvm", "cases", "by-id", id] as const,
};

/**
 * List the active alarms on a store's RVM fleet.
 *
 * @param storeId  owning store id. Pass `null` when no store is selected
 *                 yet — the hook disables itself in that case.
 * @param take     max rows to fetch; default matches the mobile app (50).
 */
export function useRvmAlarms(storeId: string | null, take = 50) {
  return useQuery({
    queryKey: rvmKeys.alarms(storeId ?? "", take),
    queryFn: () => listAlarms({ storeId: storeId as string, take }),
    enabled: Boolean(storeId),
    staleTime: 30_000,
  });
}

/**
 * Point-in-time status of a single RVM (firmware, fill %, last alarm).
 * Backed by GET /api/v1/rvm/{serial}/status?storeId=... — the serial and
 * storeId together are the cache key so we don't cross-contaminate
 * between stores that share serial numbers (shouldn't happen in prod,
 * but the defensive key keeps the cache clean during role switching).
 */
export function useRvmStatus(opts: { storeId: string | null; serial: string | null }) {
  return useQuery({
    queryKey: rvmKeys.status(opts.storeId ?? "", opts.serial ?? ""),
    queryFn: () =>
      getRvmStatus({ storeId: opts.storeId as string, serial: opts.serial as string }),
    enabled: Boolean(opts.storeId && opts.serial),
    staleTime: 15_000,
  });
}

/**
 * Reset history for a store (default window on the server is 7 days).
 * Used on the alarm-detail screen to show "resets used today" — the
 * daily cap is also carried on each reset DTO (`dailyCap`), so the UI
 * renders the quota without a second round-trip.
 */
export function useResetHistory(storeId: string | null, windowDays = 7) {
  return useQuery({
    queryKey: rvmKeys.resets(storeId ?? "", windowDays),
    queryFn: () => listResetHistory({ storeId: storeId as string, windowDays }),
    enabled: Boolean(storeId),
    staleTime: 60_000,
  });
}

/**
 * Confirm a remote reset (SCR-013). The mutation succeeds with an
 * `RvmReset` on the happy path. On quota exhaustion (GAP-003), the
 * API layer throws an Error whose `.message` is `rvm_quota_exceeded` —
 * the calling component should `catch` on that string and send the
 * user to `/store/alarms/new-case`.
 *
 * Invalidates alarms + resets for the store so the "N of M used today"
 * strip and the active-alarm list both refresh immediately.
 */
export function useConfirmReset() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ serial, body }: { serial: string; body: ConfirmResetBody }) =>
      confirmReset({ serial, body }),
    onSuccess: (reset: RvmReset) => {
      qc.invalidateQueries({ queryKey: ["rvm", "alarms", reset.storeId] });
      qc.invalidateQueries({ queryKey: ["rvm", "resets", reset.storeId] });
      qc.invalidateQueries({ queryKey: ["rvm", "status", reset.storeId] });
    },
  });
}

/**
 * Open service cases for a store — backs the SCR-003 "active cases" strip
 * on the Today dashboard. Filters server-side for statuses
 * `open,in-progress,escalated` so closed/cancelled cases don't clutter
 * the strip.
 */
export function useOpenCases(storeId: string | null) {
  return useQuery({
    queryKey: rvmKeys.openCases(storeId ?? ""),
    queryFn: () => listOpenCases({ storeId: storeId as string }),
    enabled: Boolean(storeId),
    staleTime: 30_000,
  });
}

/** Get one service case by id. */
export function useServiceCase(id: string | null) {
  return useQuery({
    queryKey: rvmKeys.caseById(id ?? ""),
    queryFn: () => getServiceCase(id as string),
    enabled: Boolean(id),
  });
}

/**
 * Open a new service case (SCR-014). On success, invalidates the owning
 * store's open-cases list so the Today dashboard strip refreshes. Seeds
 * the by-id cache so navigating straight to the new case's detail page
 * works without a second fetch.
 */
export function useCreateServiceCase() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CreateServiceCaseBody) => createServiceCase(body),
    onSuccess: (serviceCase: ServiceCase) => {
      qc.invalidateQueries({ queryKey: ["rvm", "cases", "open", serviceCase.storeId] });
      qc.setQueryData(rvmKeys.caseById(serviceCase.id), serviceCase);
    },
  });
}
