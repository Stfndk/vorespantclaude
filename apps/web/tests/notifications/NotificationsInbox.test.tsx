import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, within, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { NotificationsInbox } from "@/components/notifications/NotificationsInbox";
import type { NotificationInboxPage } from "@/types/notifications";

/**
 * Component-level tests for `<NotificationsInbox />`.
 *
 * Strategy:
 *   - Stub `window.fetch` with a small in-memory server that understands the
 *     three endpoints the proxy exposes (`/`, `/unread-count`, `/{id}/read`,
 *     `/read-all`). Using fetch-stub over MSW keeps the test feedback fast
 *     and avoids pulling in the service-worker harness for a single suite.
 *   - Each test asserts a user-visible behaviour: rendering, filtering,
 *     optimistic updates, empty states, and error recovery.
 *
 * The tests pin the clock (2026-04-22T09:00:00 CPH) so relative time
 * formatting is stable across runs.
 */

// ---- fixtures --------------------------------------------------------------

const NOW_ISO = "2026-04-22T07:00:00Z"; // 09:00 Europe/Copenhagen (summer time)

function iso(minutesAgo: number): string {
  return new Date(new Date(NOW_ISO).getTime() - minutesAgo * 60_000).toISOString();
}

const basePage: NotificationInboxPage = {
  items: [
    {
      id: "11111111-1111-1111-1111-111111111111",
      category: "alarmer",
      severity: "critical",
      title: "RVM-01: Papirstop",
      body: "Returautomaten har meldt papirstop kl. 08:45.",
      deepLink: "/store/rvm/RVM-01",
      storeId: "STORE-001",
      createdUtc: iso(10),
      readUtc: null,
    },
    {
      id: "22222222-2222-2222-2222-222222222222",
      category: "godkendelser",
      severity: "warning",
      title: "Ny medarbejder afventer godkendelse",
      body: "Mette L. har anmodet om adgang.",
      deepLink: "/store/personale",
      storeId: "STORE-001",
      createdUtc: iso(45),
      readUtc: null,
    },
    {
      id: "33333333-3333-3333-3333-333333333333",
      category: "rapporter",
      severity: "info",
      title: "Ugeopgørelse klar",
      body: "Uge 16 — 12 430 enheder indsamlet.",
      deepLink: null,
      storeId: "STORE-001",
      createdUtc: iso(60 * 26), // yesterday
      readUtc: iso(60 * 25),
    },
  ],
  unreadCount: 2,
  nextCursor: null,
};

// ---- fetch stub ------------------------------------------------------------

interface FetchCallLog {
  url: string;
  method: string;
}

function installFetchStub(initial: NotificationInboxPage): FetchCallLog[] {
  let current = structuredClone(initial);
  const log: FetchCallLog[] = [];

  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === "string" ? input : input.toString();
      const method = (init?.method ?? "GET").toUpperCase();
      log.push({ url, method });

      // Unread count
      if (url.endsWith("/unread-count") && method === "GET") {
        return new Response(JSON.stringify(current.unreadCount), {
          status: 200,
          headers: { "content-type": "application/json" },
        });
      }

      // Mark all read
      if (url.endsWith("/read-all") && method === "POST") {
        const affected = current.unreadCount;
        current = {
          ...current,
          items: current.items.map((it) =>
            it.readUtc ? it : { ...it, readUtc: new Date().toISOString() },
          ),
          unreadCount: 0,
        };
        return new Response(JSON.stringify(affected), {
          status: 200,
          headers: { "content-type": "application/json" },
        });
      }

      // Mark single read: /{id}/read
      const markMatch = url.match(/\/proxy\/notifications\/([0-9a-f-]+)\/read/i);
      if (markMatch && method === "POST") {
        const id = markMatch[1];
        let changed = false;
        current = {
          ...current,
          items: current.items.map((it) => {
            if (it.id === id && it.readUtc === null) {
              changed = true;
              return { ...it, readUtc: new Date().toISOString() };
            }
            return it;
          }),
          unreadCount: changed ? Math.max(0, current.unreadCount - 1) : current.unreadCount,
        };
        return new Response("", { status: 204 });
      }

      // Inbox page — supports onlyUnread filter.
      if (url.includes("/proxy/notifications/") && method === "GET") {
        const parsed = new URL(url, "http://localhost");
        const onlyUnread = parsed.searchParams.get("onlyUnread") === "true";
        const items = onlyUnread
          ? current.items.filter((it) => it.readUtc === null)
          : current.items;
        const body: NotificationInboxPage = {
          items,
          unreadCount: current.unreadCount,
          nextCursor: null,
        };
        return new Response(JSON.stringify(body), {
          status: 200,
          headers: { "content-type": "application/json" },
        });
      }

      return new Response("not found", { status: 404 });
    }),
  );

  return log;
}

// ---- provider wrapper ------------------------------------------------------

function renderWithClient(ui: ReactNode) {
  const qc = new QueryClient({
    defaultOptions: {
      queries: { retry: false, staleTime: 0, gcTime: 0 },
      mutations: { retry: false },
    },
  });
  return render(<QueryClientProvider client={qc}>{ui}</QueryClientProvider>);
}

// ---- tests -----------------------------------------------------------------

describe("NotificationsInbox", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(NOW_ISO));
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it("renders the unread pill with the server-reported count", async () => {
    installFetchStub(basePage);
    renderWithClient(<NotificationsInbox />);

    // The list itself is enough to prove the fetch landed and mapped through React Query.
    expect(await screen.findByText("RVM-01: Papirstop")).toBeInTheDocument();
    // Header badge — "2 ulæste".
    expect(screen.getByText(/^2 ulæste$/)).toBeInTheDocument();
  });

  it("groups items by Copenhagen calendar day with Danish labels", async () => {
    installFetchStub(basePage);
    renderWithClient(<NotificationsInbox />);

    await screen.findByText("RVM-01: Papirstop");

    // Two separator dividers: "I dag ·" and "I går ·".
    const separators = screen.getAllByRole("separator");
    expect(separators.map((n) => n.textContent)).toEqual(
      expect.arrayContaining([expect.stringMatching(/^I dag · /), expect.stringMatching(/^I går · /)]),
    );
  });

  it('"Ulæste" filter hides already-read rows', async () => {
    installFetchStub(basePage);
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    renderWithClient(<NotificationsInbox />);

    await screen.findByText("RVM-01: Papirstop");
    expect(screen.getByText("Ugeopgørelse klar")).toBeInTheDocument();

    await user.click(screen.getByRole("tab", { name: /Ulæste/i }));

    await waitFor(() => {
      expect(screen.queryByText("Ugeopgørelse klar")).not.toBeInTheDocument();
    });
    expect(screen.getByText("RVM-01: Papirstop")).toBeInTheDocument();
  });

  it('"Vigtige" filter keeps only critical/warning rows (client-side)', async () => {
    installFetchStub(basePage);
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    renderWithClient(<NotificationsInbox />);

    await screen.findByText("RVM-01: Papirstop");
    await user.click(screen.getByRole("tab", { name: /Vigtige/i }));

    await waitFor(() => {
      // The info-severity weekly report is filtered out.
      expect(screen.queryByText("Ugeopgørelse klar")).not.toBeInTheDocument();
    });
    expect(screen.getByText("RVM-01: Papirstop")).toBeInTheDocument();
    expect(screen.getByText("Ny medarbejder afventer godkendelse")).toBeInTheDocument();
  });

  it('"Markér alle som læst" optimistically zeroes the unread count', async () => {
    installFetchStub(basePage);
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    renderWithClient(<NotificationsInbox />);

    await screen.findByText("RVM-01: Papirstop");
    expect(screen.getByText("2 ulæste")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /Markér alle som læst/i }));

    // Optimistic path: header collapses to "Alt læst" immediately.
    await waitFor(() => {
      expect(screen.getByText(/Alt læst/i)).toBeInTheDocument();
    });
  });

  it("renders the empty state when the inbox is empty", async () => {
    installFetchStub({ items: [], unreadCount: 0, nextCursor: null });
    renderWithClient(<NotificationsInbox />);

    expect(await screen.findByText(/Ingen notifikationer/i)).toBeInTheDocument();
  });

  it("surfaces the error state when the API returns 500", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(async () =>
        new Response(JSON.stringify({ title: "Server error", status: 500 }), { status: 500 }),
      ),
    );
    renderWithClient(<NotificationsInbox />);

    const banner = await screen.findByText(/Kunne ikke hente notifikationer/i);
    expect(banner).toBeInTheDocument();
    expect(within(banner.parentElement as HTMLElement).getByRole("button", { name: /Prøv igen/i }))
      .toBeInTheDocument();
  });
});
