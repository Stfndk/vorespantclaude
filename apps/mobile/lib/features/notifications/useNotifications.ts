/**
 * React Query hooks for the notifications inbox + preferences (GAP-007).
 *
 * Endpoints on the server side live in
 * `services/api/src/Vorespant.Api/Notifications/*Endpoints.cs`.
 */

import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type InfiniteData,
  type UseInfiniteQueryResult,
  type UseMutationResult,
  type UseQueryResult,
} from "@tanstack/react-query";
import { api } from "@/lib/api/client";
import type {
  InboxPage,
  NotificationCategory,
  PreferencesPayload,
} from "./types";

export interface InboxQueryOptions {
  readonly onlyUnread?: boolean;
  readonly category?: NotificationCategory | null;
}

/**
 * Cache-key factory. Kept in a single object so call sites can do
 * `qc.invalidateQueries({ queryKey: notificationsKeys.all })` without
 * accidentally missing a key shape elsewhere.
 */
export const notificationsKeys = {
  all: ["notifications"] as const,
  inbox: (opts: InboxQueryOptions) =>
    [
      "notifications",
      "inbox",
      opts.onlyUnread ?? false,
      opts.category ?? null,
    ] as const,
  unreadCount: ["notifications", "unread-count"] as const,
  preferences: ["notifications", "preferences"] as const,
};

const PAGE_SIZE = 25;

/**
 * Paged inbox — one call per scroll-tail. Returns the full accumulated list
 * via `data.pages.flatMap(p => p.items)`.
 *
 * @param opts.onlyUnread  When true, the server filters out already-read items.
 * @param opts.category    When set, restrict to a single notification category.
 */
export function useInbox(
  opts: InboxQueryOptions = {},
): UseInfiniteQueryResult<InfiniteData<InboxPage, string | null>, Error> {
  return useInfiniteQuery<InboxPage, Error, InfiniteData<InboxPage, string | null>, readonly unknown[], string | null>({
    queryKey: notificationsKeys.inbox(opts),
    queryFn: ({ pageParam }) => {
      const params = new URLSearchParams();
      params.set("pageSize", String(PAGE_SIZE));
      if (pageParam) params.set("cursor", pageParam);
      if (opts.onlyUnread) params.set("onlyUnread", "true");
      if (opts.category) params.set("category", opts.category);
      return api<InboxPage>(`/api/v1/notifications?${params.toString()}`);
    },
    initialPageParam: null,
    getNextPageParam: (last) => last.nextCursor ?? null,
    staleTime: 30_000,
  });
}

/**
 * Lightweight polling query for the red-dot badge on the More tab.
 *
 * The server ignores `category` filters here — the badge reflects *all*
 * unread notifications across categories. Refetches every 60 s so the badge
 * updates without user interaction even when the inbox tab is not focused.
 */
export function useUnreadCount(): UseQueryResult<{ count: number }, Error> {
  return useQuery<{ count: number }, Error>({
    queryKey: notificationsKeys.unreadCount,
    queryFn: () => api<{ count: number }>("/api/v1/notifications/unread-count"),
    refetchInterval: 60_000,
    staleTime: 30_000,
  });
}

/**
 * Mark a single inbox item as read. Optimistically flips the item's
 * `readUtc` in every cached inbox page so the list doesn't flash.
 *
 * On error we let React Query roll back automatically because we snapshot
 * the previous pages in `onMutate` and restore them in `onError`.
 */
export function useMarkRead(): UseMutationResult<void, Error, string> {
  const qc = useQueryClient();
  return useMutation<
    void,
    Error,
    string,
    { snapshots: [readonly unknown[], InfiniteData<InboxPage, string | null> | undefined][] }
  >({
    mutationFn: (id) =>
      api<void>(`/api/v1/notifications/${id}/read`, { method: "POST" }),
    onMutate: async (id) => {
      await qc.cancelQueries({ queryKey: notificationsKeys.all });
      const snapshots: [readonly unknown[], InfiniteData<InboxPage, string | null> | undefined][] =
        qc.getQueriesData<InfiniteData<InboxPage, string | null>>({
          queryKey: ["notifications", "inbox"],
        });
      const nowUtc = new Date().toISOString();
      for (const [key] of snapshots) {
        qc.setQueryData<InfiniteData<InboxPage, string | null>>(key, (prev) => {
          if (!prev) return prev;
          return {
            ...prev,
            pages: prev.pages.map((page) => ({
              ...page,
              unreadCount: Math.max(0, page.unreadCount - (
                page.items.some((it) => it.id === id && it.readUtc === null) ? 1 : 0
              )),
              items: page.items.map((it) =>
                it.id === id && it.readUtc === null ? { ...it, readUtc: nowUtc } : it,
              ),
            })),
          };
        });
      }
      // Decrement the badge count preemptively so the More tab dot disappears.
      qc.setQueryData<{ count: number }>(notificationsKeys.unreadCount, (prev) =>
        prev ? { count: Math.max(0, prev.count - 1) } : prev,
      );
      return { snapshots };
    },
    onError: (_err, _id, ctx) => {
      if (!ctx) return;
      for (const [key, data] of ctx.snapshots) {
        qc.setQueryData(key, data);
      }
    },
    onSettled: () => {
      void qc.invalidateQueries({ queryKey: notificationsKeys.unreadCount });
    },
  });
}

/**
 * Bulk mark-all-as-read — called from the inbox header's "Markér alle som læst".
 * We invalidate instead of patching because the result set can be large.
 */
export function useMarkAllRead(): UseMutationResult<void, Error, void> {
  const qc = useQueryClient();
  return useMutation<void, Error, void>({
    mutationFn: () =>
      api<void>("/api/v1/notifications/read-all", { method: "POST" }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: notificationsKeys.all });
    },
  });
}

/** Load the current user's per-category preferences (SCR-101). */
export function usePreferences(): UseQueryResult<PreferencesPayload, Error> {
  return useQuery<PreferencesPayload, Error>({
    queryKey: notificationsKeys.preferences,
    queryFn: () => api<PreferencesPayload>("/api/v1/notifications/preferences"),
    staleTime: 5 * 60_000,
  });
}

/**
 * Save the full preferences payload. The server accepts an idempotent PUT of
 * the whole collection, so we don't need per-row patches.
 */
export function useSavePreferences(): UseMutationResult<
  PreferencesPayload,
  Error,
  PreferencesPayload
> {
  const qc = useQueryClient();
  return useMutation<PreferencesPayload, Error, PreferencesPayload>({
    mutationFn: (body) =>
      api<PreferencesPayload>("/api/v1/notifications/preferences", {
        method: "PUT",
        headers: { "content-type": "application/json" },
        body: JSON.stringify(body),
      }),
    onSuccess: (fresh) => {
      qc.setQueryData(notificationsKeys.preferences, fresh);
    },
  });
}
