"use client";

import {
  useMutation,
  useQuery,
  useQueryClient,
  keepPreviousData,
} from "@tanstack/react-query";
import {
  cancelVisit,
  createVisit,
  getVisit,
  getVisitCalendar,
  listUpcomingVisits,
  listVisitSlots,
  rescheduleVisit,
} from "@/lib/visits-api";
import type {
  CancelVisitBody,
  CreateVisitBody,
  RescheduleVisitBody,
  Visit,
} from "@/types/visits";

/**
 * React Query hooks for the visits surface.
 *
 * Read hooks: `useUpcomingVisits`, `useVisit`, `useVisitCalendar`,
 * `useVisitSlots`. Stale-while-revalidate is set via global defaults in
 * `AppProviders` — the hooks below override `staleTime` where the UI needs
 * tighter freshness (e.g. the slot picker's 30s to reflect someone else's
 * booking).
 *
 * Mutation hooks: `useCreateVisit`, `useRescheduleVisit`, `useCancelVisit`.
 * All three invalidate the relevant lists + calendar on settle so the Today
 * hero card + calendar grid refresh immediately after a successful change.
 */

/** All query keys in one place so invalidation is unambiguous. */
export const visitsKeys = {
  all: ["visits"] as const,
  upcoming: (storeId: string, windowDays: number) =>
    ["visits", "upcoming", storeId, windowDays] as const,
  byId: (id: string) => ["visits", "by-id", id] as const,
  calendar: (storeId: string, year: number, month: number) =>
    ["visits", "calendar", storeId, year, month] as const,
  slots: (storeId: string, date: string) =>
    ["visits", "slots", storeId, date] as const,
};

/**
 * List upcoming visits for a store within the given window.
 *
 * @param storeId     owning store id. Pass `null` when no store is selected
 *                    yet — the hook disables itself in that case.
 * @param windowDays  how far forward to look; default matches the mobile app (30).
 */
export function useUpcomingVisits(storeId: string | null, windowDays = 30) {
  return useQuery({
    queryKey: visitsKeys.upcoming(storeId ?? "", windowDays),
    queryFn: () => listUpcomingVisits({ storeId: storeId as string, windowDays }),
    enabled: Boolean(storeId),
    staleTime: 30_000,
  });
}

/** Get one visit by id. Returns `null` when the server responded 404. */
export function useVisit(id: string | null) {
  return useQuery({
    queryKey: visitsKeys.byId(id ?? ""),
    queryFn: () => getVisit(id as string),
    enabled: Boolean(id),
  });
}

/**
 * Month-scoped visit calendar. `keepPreviousData` keeps the existing grid on
 * screen while the user arrows to the next month — prevents a flash of empty
 * cells.
 */
export function useVisitCalendar(opts: {
  storeId: string | null;
  year: number;
  month: number;
}) {
  return useQuery({
    queryKey: visitsKeys.calendar(opts.storeId ?? "", opts.year, opts.month),
    queryFn: () =>
      getVisitCalendar({ storeId: opts.storeId as string, year: opts.year, month: opts.month }),
    enabled: Boolean(opts.storeId),
    staleTime: 60_000,
    placeholderData: keepPreviousData,
  });
}

/**
 * Bookable slots for a given date + store. Shorter staleTime than other
 * queries because someone else may book while the current user is picking.
 */
export function useVisitSlots(storeId: string | null, date: string | null) {
  return useQuery({
    queryKey: visitsKeys.slots(storeId ?? "", date ?? ""),
    queryFn: () => listVisitSlots({ storeId: storeId as string, date: date as string }),
    enabled: Boolean(storeId && date),
    staleTime: 15_000,
    refetchOnWindowFocus: true,
  });
}

/**
 * Create a new visit. On success, invalidates the upcoming list + calendar
 * for the owning store so the Today hero card and calendar grid refresh.
 */
export function useCreateVisit() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: CreateVisitBody) => createVisit(body),
    onSuccess: (visit: Visit) => {
      qc.invalidateQueries({ queryKey: ["visits", "upcoming", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "calendar", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "slots", visit.storeId] });
      qc.setQueryData(visitsKeys.byId(visit.id), visit);
    },
  });
}

/**
 * Reschedule an existing visit to a new slot. Invalidates every visit cache
 * for the owning store — the old slot should reappear as available and the
 * new slot should show as consumed.
 */
export function useRescheduleVisit() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: RescheduleVisitBody }) =>
      rescheduleVisit(id, body),
    onSuccess: (visit: Visit) => {
      qc.invalidateQueries({ queryKey: ["visits", "upcoming", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "calendar", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "slots", visit.storeId] });
      qc.setQueryData(visitsKeys.byId(visit.id), visit);
    },
  });
}

/** Cancel an existing visit. Invalidates the owning store's lists on success. */
export function useCancelVisit() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body?: CancelVisitBody }) =>
      cancelVisit(id, body),
    onSuccess: (visit: Visit) => {
      qc.invalidateQueries({ queryKey: ["visits", "upcoming", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "calendar", visit.storeId] });
      qc.invalidateQueries({ queryKey: ["visits", "slots", visit.storeId] });
      qc.setQueryData(visitsKeys.byId(visit.id), visit);
    },
  });
}
