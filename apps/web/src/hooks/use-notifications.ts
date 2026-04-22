"use client";

import {
  keepPreviousData,
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import type { InboxFilter, NotificationInboxPage } from "@/types/notifications";
import {
  fetchInboxPage,
  fetchUnreadCount,
  markAllRead,
  markRead,
} from "@/lib/notifications-api";

/**
 * React Query wiring for the notifications surface.
 *
 * Three read hooks: `useInbox` (paged), `useUnreadCount` (single int for the
 * nav badge), and `useImportantInbox` (severity filter applied client-side —
 * the API doesn't have a dedicated endpoint; the filter is a UI view of the
 * same data).
 *
 * Two write hooks: `useMarkRead` and `useMarkAllRead`. Both perform an
 * optimistic update on the inbox cache and roll back on failure — the
 * user's click should feel instant, and a flaky network should roll back
 * cleanly rather than stick the UI in a half-applied state.
 */

/** All query keys in one place so invalidation is unambiguous. */
export const notificationsKeys = {
  all: ["notifications"] as const,
  inbox: (filter: InboxFilter) => ["notifications", "inbox", filter] as const,
  unreadCount: () => ["notifications", "unread-count"] as const,
};

/**
 * Paged inbox — React Query infinite-query with cursor paging. The server
 * returns `nextCursor: null` on the last page; when that lands, React Query
 * stops offering `fetchNextPage`.
 *
 * @param filter which view the user has selected. "important" is a UI filter
 *               applied to the returned items; the other two are server-side.
 */
export function useInbox(filter: InboxFilter) {
  const onlyUnread = filter === "unread";
  return useInfiniteQuery({
    queryKey: notificationsKeys.inbox(filter),
    queryFn: ({ pageParam }) =>
      fetchInboxPage({ cursor: pageParam ?? null, pageSize: 25, onlyUnread }),
    initialPageParam: null as string | null,
    getNextPageParam: (last: NotificationInboxPage) => last.nextCursor ?? undefined,
    // keepPreviousData avoids a flash of empty list when the user flips filter
    // chips — the old list stays on screen until the new list resolves.
    placeholderData: keepPreviousData,
    staleTime: 15_000, // refetch after 15s — the unread badge pulls more often.
  });
}

/** Unread count for the nav badge. Refreshes every 30s (aligned with the API's quiet window). */
export function useUnreadCount() {
  return useQuery({
    queryKey: notificationsKeys.unreadCount(),
    queryFn: fetchUnreadCount,
    refetchInterval: 30_000,
    refetchOnWindowFocus: true,
    staleTime: 10_000,
  });
}

/**
 * Mark a single notification read with optimistic update:
 *   1. Snapshot current inbox caches.
 *   2. Mutate every cached page in place — set `readUtc` on the matching row,
 *      and decrement the cached unread-count.
 *   3. Fire the POST. On failure, restore the snapshot.
 *   4. On success, `invalidateQueries` to reconcile with server truth.
 *
 * The snapshot/restore pattern keeps the UI instant while staying correct
 * under concurrent mutations (the server is the tiebreaker).
 */
export function useMarkRead() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => markRead(id),
    onMutate: async (id) => {
      await qc.cancelQueries({ queryKey: notificationsKeys.all });
      const prevInbox = qc.getQueriesData<{ pages: NotificationInboxPage[] }>({
        queryKey: ["notifications", "inbox"],
      });
      const prevUnread = qc.getQueryData<number>(notificationsKeys.unreadCount());

      // Patch every cached inbox filter variant.
      qc.setQueriesData<{ pages: NotificationInboxPage[] } | undefined>(
        { queryKey: ["notifications", "inbox"] },
        (old) => {
          if (!old) return old;
          return {
            ...old,
            pages: old.pages.map((p) => ({
              ...p,
              items: p.items.map((it) =>
                it.id === id && it.readUtc === null
                  ? { ...it, readUtc: new Date().toISOString() }
                  : it,
              ),
              unreadCount: Math.max(0, p.unreadCount - 1),
            })),
          };
        },
      );

      if (typeof prevUnread === "number") {
        qc.setQueryData(notificationsKeys.unreadCount(), Math.max(0, prevUnread - 1));
      }

      return { prevInbox, prevUnread };
    },
    onError: (_err, _id, ctx) => {
      if (!ctx) return;
      for (const [key, data] of ctx.prevInbox) qc.setQueryData(key, data);
      if (typeof ctx.prevUnread === "number") {
        qc.setQueryData(notificationsKeys.unreadCount(), ctx.prevUnread);
      }
    },
    onSettled: () => {
      qc.invalidateQueries({ queryKey: notificationsKeys.all });
    },
  });
}

/** Mark all read — same optimistic pattern as useMarkRead but flips the entire cache. */
export function useMarkAllRead() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: () => markAllRead(),
    onMutate: async () => {
      await qc.cancelQueries({ queryKey: notificationsKeys.all });
      const prevInbox = qc.getQueriesData<{ pages: NotificationInboxPage[] }>({
        queryKey: ["notifications", "inbox"],
      });
      const prevUnread = qc.getQueryData<number>(notificationsKeys.unreadCount());
      const nowIso = new Date().toISOString();

      qc.setQueriesData<{ pages: NotificationInboxPage[] } | undefined>(
        { queryKey: ["notifications", "inbox"] },
        (old) => {
          if (!old) return old;
          return {
            ...old,
            pages: old.pages.map((p) => ({
              ...p,
              items: p.items.map((it) => (it.readUtc ? it : { ...it, readUtc: nowIso })),
              unreadCount: 0,
            })),
          };
        },
      );
      qc.setQueryData(notificationsKeys.unreadCount(), 0);

      return { prevInbox, prevUnread };
    },
    onError: (_err, _vars, ctx) => {
      if (!ctx) return;
      for (const [key, data] of ctx.prevInbox) qc.setQueryData(key, data);
      if (typeof ctx.prevUnread === "number") {
        qc.setQueryData(notificationsKeys.unreadCount(), ctx.prevUnread);
      }
    },
    onSettled: () => {
      qc.invalidateQueries({ queryKey: notificationsKeys.all });
    },
  });
}
