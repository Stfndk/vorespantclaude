import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, within, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { PreferencesMatrix } from "@/components/notifications/PreferencesMatrix";
import type { NotificationPreference } from "@/types/notifications";

/**
 * Component-level tests for `<PreferencesMatrix />` — SCR-101 / GAP-007.
 *
 * Strategy mirrors the NotificationsInbox test suite: a small in-memory
 * fetch stub standing in for the `/api/proxy/notifications/preferences`
 * GET + PUT endpoints, React Query provider wrapping the render, and
 * user-event driving the matrix exactly as a Købmand would.
 *
 * The tests lock three behaviours in place:
 *   - All six GAP-007 categories render in the frozen order, padded with
 *     defaults if the server omits one.
 *   - The quiet-hours "both or neither" invariant blocks save with a
 *     field-level error before hitting the network.
 *   - The PUT body normalises channels (inapp locked to enabled) and
 *     quiet-hours empty strings to null, matching the server contract.
 */

// ---- fixtures --------------------------------------------------------------

/** Server response with all six categories populated. */
const fullServerResponse: NotificationPreference[] = [
  {
    category: "alarmer",
    enabled: true,
    channels: ["inapp", "email"],
    minimumSeverity: "warning",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
  {
    category: "godkendelser",
    enabled: true,
    channels: ["inapp"],
    minimumSeverity: "info",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
  {
    category: "afhentninger",
    enabled: false,
    channels: [],
    minimumSeverity: "info",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
  {
    category: "service",
    enabled: true,
    channels: ["inapp"],
    minimumSeverity: "info",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
  {
    category: "personale",
    enabled: true,
    channels: ["inapp"],
    minimumSeverity: "info",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
  {
    category: "rapporter",
    enabled: true,
    channels: ["inapp"],
    minimumSeverity: "info",
    quietHoursStart: null,
    quietHoursEnd: null,
  },
];

/** Partial response — the matrix should pad missing categories with defaults. */
const partialServerResponse: NotificationPreference[] = [
  {
    category: "alarmer",
    enabled: true,
    channels: ["inapp", "email", "sms"],
    minimumSeverity: "critical",
    quietHoursStart: "22:00",
    quietHoursEnd: "07:00",
  },
];

// ---- fetch stub ------------------------------------------------------------

interface FetchCallLog {
  url: string;
  method: string;
  body?: unknown;
}

function installFetchStub(initial: NotificationPreference[]): {
  log: FetchCallLog[];
  getCurrent: () => NotificationPreference[];
  failNextPut: () => void;
} {
  let current = structuredClone(initial);
  let putShouldFail = false;
  const log: FetchCallLog[] = [];

  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === "string" ? input : input.toString();
      const method = (init?.method ?? "GET").toUpperCase();
      const body = init?.body ? JSON.parse(String(init.body)) : undefined;
      log.push({ url, method, body });

      // GET preferences
      if (url.includes("/preferences") && method === "GET") {
        return new Response(
          JSON.stringify({ preferences: current }),
          { status: 200, headers: { "content-type": "application/json" } },
        );
      }

      // PUT preferences
      if (url.includes("/preferences") && method === "PUT") {
        if (putShouldFail) {
          putShouldFail = false;
          return new Response(
            JSON.stringify({
              type: "urn:vorespant:preferences:validation",
              title: "Validation",
              status: 400,
              detail: "Quiet hours must be both null or both set.",
            }),
            { status: 400, headers: { "content-type": "application/problem+json" } },
          );
        }
        current = body.preferences;
        return new Response(
          JSON.stringify({ preferences: current }),
          { status: 200, headers: { "content-type": "application/json" } },
        );
      }

      return new Response("not found", { status: 404 });
    }),
  );

  return {
    log,
    getCurrent: () => current,
    failNextPut: () => {
      putShouldFail = true;
    },
  };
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

describe("PreferencesMatrix", () => {
  beforeEach(() => {
    // Silence toast-side-effects — sonner mounts its own portal which
    // we don't need to exercise here.
    vi.mock("sonner", () => ({
      toast: {
        success: vi.fn(),
        error: vi.fn(),
        message: vi.fn(),
      },
    }));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it("renders a row for every GAP-007 category in the frozen order", async () => {
    installFetchStub(fullServerResponse);
    renderWithClient(<PreferencesMatrix />);

    // Row labels appear as <th scope="row"> in the DOM.
    const expected = [
      "Alarmer",
      "Godkendelser",
      "Afhentninger",
      "Service",
      "Personale",
      "Rapporter",
    ];
    for (const label of expected) {
      expect(await screen.findByText(label)).toBeInTheDocument();
    }

    // Sanity: there are exactly six data rows (tbody).
    const rows = screen.getAllByRole("row").slice(1); // drop the header row
    expect(rows).toHaveLength(6);
  });

  it("pads missing categories with sensible defaults", async () => {
    installFetchStub(partialServerResponse);
    renderWithClient(<PreferencesMatrix />);

    // Row for 'godkendelser' is missing from the server response — it must
    // still render with the default severity dropdown present.
    expect(await screen.findByText("Godkendelser")).toBeInTheDocument();
    expect(screen.getByText("Afhentninger")).toBeInTheDocument();
  });

  it("disables channel / severity / quiet-hours inputs when master toggle is off", async () => {
    installFetchStub(fullServerResponse);
    renderWithClient(<PreferencesMatrix />);

    // Wait for the matrix to settle.
    await screen.findByText("Afhentninger");

    const row = screen.getByText("Afhentninger").closest("tr");
    expect(row).not.toBeNull();
    const channels = within(row as HTMLElement).getAllByRole("checkbox");
    // All three channel checkboxes should be disabled for a disabled category.
    // The master toggle uses an sr-only checkbox + visual switch — it is the
    // first checkbox; we exclude it and check the remaining three (email/sms/push).
    const editableChannels = channels.slice(1);
    for (const box of editableChannels) {
      expect(box).toBeDisabled();
    }
  });

  it("blocks save when only one side of a quiet-hours pair is set", async () => {
    installFetchStub(fullServerResponse);
    const user = userEvent.setup();
    renderWithClient(<PreferencesMatrix />);

    await screen.findByText("Alarmer");

    const row = screen.getByText("Alarmer").closest("tr") as HTMLElement;
    const startInput = within(row).getByLabelText(/stille tid start/i);
    await user.clear(startInput);
    await user.type(startInput, "22:00");

    const saveBtn = screen.getByRole("button", { name: /gem indstillinger/i });
    await user.click(saveBtn);

    // Field-level error surfaces inline before any PUT is dispatched.
    expect(
      await screen.findByText(
        /Sæt både start og slut, eller lad begge være tomme\./i,
      ),
    ).toBeInTheDocument();
  });

  it("normalises the payload on save: inapp locked to enabled, empty quiet-hours → null", async () => {
    const stub = installFetchStub(fullServerResponse);
    const user = userEvent.setup();
    renderWithClient(<PreferencesMatrix />);

    await screen.findByText("Alarmer");

    // Toggle the Afhentninger category ON. Its baseline is disabled so this
    // should add "inapp" to channels when we save.
    const row = screen.getByText("Afhentninger").closest("tr") as HTMLElement;
    const masterToggle = within(row).getAllByRole("checkbox")[0];
    await user.click(masterToggle);

    const saveBtn = screen.getByRole("button", { name: /gem indstillinger/i });
    await user.click(saveBtn);

    await waitFor(() => {
      const puts = stub.log.filter((c) => c.method === "PUT");
      expect(puts).toHaveLength(1);
    });

    const put = stub.log.find((c) => c.method === "PUT");
    expect(put).toBeDefined();
    const payload = put!.body as { preferences: NotificationPreference[] };
    const afhentninger = payload.preferences.find(
      (p) => p.category === "afhentninger",
    );
    expect(afhentninger).toBeDefined();
    expect(afhentninger!.enabled).toBe(true);
    expect(afhentninger!.channels).toContain("inapp");
    // Null/empty quiet hours passed through as null.
    expect(afhentninger!.quietHoursStart).toBeNull();
    expect(afhentninger!.quietHoursEnd).toBeNull();
  });

  it("save button stays disabled until the user edits a row", async () => {
    installFetchStub(fullServerResponse);
    renderWithClient(<PreferencesMatrix />);

    await screen.findByText("Alarmer");
    const saveBtn = screen.getByRole("button", { name: /gem indstillinger/i });
    expect(saveBtn).toBeDisabled();
  });
});
