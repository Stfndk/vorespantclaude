"use client";

import { Fragment, useMemo, useState } from "react";
import { useInbox, useMarkAllRead, useMarkRead } from "@/hooks/use-notifications";
import type { InboxFilter, NotificationItem } from "@/types/notifications";
import { formatDayHeaderDa } from "@/lib/format-relative";
import { NotificationRow } from "./NotificationRow";
import { NotificationsFilters } from "./NotificationsFilters";

/**
 * The composed inbox screen: header, filter tablist, list, pagination
 * sentinel, and the "Markér alle som læst" action.
 *
 * The list is grouped by day using `formatDayHeaderDa` so the user can scan
 * the timeline (I dag · I går · Onsdag · ... · 14. april 2026). Grouping is
 * done client-side from the ordered server response — the API always returns
 * newest-first, so day boundaries fall naturally.
 */
export function NotificationsInbox() {
  const [filter, setFilter] = useState<InboxFilter>("all");
  const inbox = useInbox(filter);
  const markRead = useMarkRead();
  const markAllRead = useMarkAllRead();

  const allItems = useMemo(
    () => inbox.data?.pages.flatMap((p) => p.items) ?? [],
    [inbox.data],
  );

  // "Vigtige" is a UI filter over the "all" feed — the API doesn't have a
  // dedicated endpoint. We keep this client-side because the volume is
  // small (inbox rarely exceeds a few hundred rows per user) and it saves
  // a round trip when the user flips between the three chips.
  const visibleItems = useMemo(() => {
    if (filter === "important") {
      return allItems.filter(
        (it) => it.severity.toLowerCase() === "critical" || it.severity.toLowerCase() === "warning",
      );
    }
    return allItems;
  }, [allItems, filter]);

  const unreadCount = inbox.data?.pages[0]?.unreadCount ?? 0;
  const totalCount = allItems.length;
  const importantCount = useMemo(
    () =>
      allItems.filter(
        (it) =>
          it.readUtc === null &&
          (it.severity.toLowerCase() === "critical" || it.severity.toLowerCase() === "warning"),
      ).length,
    [allItems],
  );

  // Group rows by day-key (Europe/Copenhagen) so the divider headers match
  // the user's wall clock, not UTC. We compute the key directly from ISO
  // substrings to stay hydration-safe — no tz lookups in the render path.
  const groups = useMemo(() => groupByDay(visibleItems), [visibleItems]);

  const handleOpen = (item: NotificationItem) => {
    if (item.readUtc === null) markRead.mutate(item.id);
    // Deep-link navigation is handled by the <Link> in NotificationRow.
  };

  return (
    <section className="flex flex-col">
      <header className="flex items-center gap-3 border-b border-[#e4e4e2] bg-white px-5 py-4">
        <h1 className="text-[20px] font-bold tracking-[-0.01em] text-drs-gray">Notifikationer</h1>
        {unreadCount > 0 && (
          <span className="rounded-full bg-drs-green px-2 py-0.5 text-[11px] font-bold text-white">
            {unreadCount} ulæste
          </span>
        )}
      </header>

      <NotificationsFilters
        value={filter}
        onChange={setFilter}
        totalCount={totalCount}
        unreadCount={unreadCount}
        importantCount={importantCount}
      />

      <div className="flex items-center justify-between border-b border-[#e4e4e2] bg-white px-5 py-3 text-[12px]">
        <span className="text-drs-gray-light">
          {unreadCount === 0 ? "Alt læst" : `${unreadCount} ulæste`}
        </span>
        <button
          type="button"
          disabled={unreadCount === 0 || markAllRead.isPending}
          onClick={() => markAllRead.mutate()}
          className="font-semibold text-drs-blue hover:underline disabled:cursor-not-allowed disabled:opacity-40 disabled:hover:no-underline"
        >
          Markér alle som læst
        </button>
      </div>

      <div
        id="notifications-list"
        role="tabpanel"
        aria-label="Notifikationer"
        className="flex-1 space-y-2 bg-[#f5f5f3] pb-10"
      >
        {inbox.isLoading && <LoadingState />}

        {!inbox.isLoading && visibleItems.length === 0 && <EmptyState filter={filter} />}

        {groups.map((group) => (
          <Fragment key={group.key}>
            <div
              className="px-5 pb-2 pt-3.5 text-[11px] font-bold uppercase tracking-[0.06em] text-drs-gray-light"
              role="separator"
            >
              {group.label}
            </div>
            <div className="space-y-1 px-3.5">
              {group.items.map((item) => (
                <NotificationRow key={item.id} item={item} onOpen={handleOpen} />
              ))}
            </div>
          </Fragment>
        ))}

        {inbox.hasNextPage && (
          <div className="flex justify-center pt-6">
            <button
              type="button"
              onClick={() => inbox.fetchNextPage()}
              disabled={inbox.isFetchingNextPage}
              className="rounded-drs border border-[#e4e4e2] bg-white px-4 py-2 text-[13px] font-semibold text-drs-gray hover:bg-[#fafaf8] disabled:opacity-50"
            >
              {inbox.isFetchingNextPage ? "Henter…" : "Vis ældre"}
            </button>
          </div>
        )}

        {inbox.isError && (
          <div className="mx-5 mt-4 rounded-drs border border-[#c0392b] bg-[#fdecea] p-4 text-[13px] text-[#7a2a22]">
            Kunne ikke hente notifikationer. Prøv igen om et øjeblik.
            <button
              type="button"
              onClick={() => inbox.refetch()}
              className="ml-3 font-semibold underline"
            >
              Prøv igen
            </button>
          </div>
        )}
      </div>
    </section>
  );
}

/** Simple skeleton while the first page loads. */
function LoadingState() {
  return (
    <div className="space-y-2 px-3.5 pt-4" aria-live="polite" aria-busy>
      {Array.from({ length: 3 }).map((_, i) => (
        <div
          key={i}
          className="h-[76px] animate-pulse rounded-drs bg-white shadow-[0_1px_2px_rgba(87,87,86,0.04)]"
        />
      ))}
    </div>
  );
}

function EmptyState({ filter }: { filter: InboxFilter }) {
  const messages: Record<InboxFilter, { title: string; body: string }> = {
    all: {
      title: "Ingen notifikationer",
      body: "Når der sker noget nyt i din butik, dukker det op her.",
    },
    unread: {
      title: "Alt læst",
      body: "Du har styr på alt. Godt gået.",
    },
    important: {
      title: "Ingen vigtige notifikationer",
      body: "Der er ingen alarmer eller advarsler lige nu.",
    },
  };
  const msg = messages[filter];
  return (
    <div className="mx-auto max-w-md px-6 py-16 text-center">
      <h2 className="text-[16px] font-bold text-drs-gray">{msg.title}</h2>
      <p className="mt-1 text-[13px] text-[#7a7a79]">{msg.body}</p>
    </div>
  );
}

/**
 * Group notification items by their Copenhagen-local calendar day. Grouping
 * is stable — the API already orders newest-first, so successive items with
 * the same day fall into the same group without any sort.
 */
function groupByDay(items: NotificationItem[]): Array<{
  key: string;
  label: string;
  items: NotificationItem[];
}> {
  const groups: Array<{ key: string; label: string; items: NotificationItem[] }> = [];
  const now = new Date();

  for (const item of items) {
    const key = new Intl.DateTimeFormat("en-CA", {
      timeZone: "Europe/Copenhagen",
      year: "numeric",
      month: "2-digit",
      day: "2-digit",
    }).format(new Date(item.createdUtc));

    const current = groups[groups.length - 1];
    if (current && current.key === key) {
      current.items.push(item);
    } else {
      groups.push({ key, label: formatDayHeaderDa(item.createdUtc, now), items: [item] });
    }
  }

  return groups;
}
