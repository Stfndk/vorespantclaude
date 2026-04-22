import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { CalendarGrid } from "@/components/store/calendar-grid";

/**
 * Component tests for {@link CalendarGrid}.
 *
 * Focus areas:
 *   - Month math: correct day count for 30/31/leap-year Februaries.
 *   - Monday-first heading layout.
 *   - Roving tabindex — only one cell is reachable via Tab.
 *   - Arrow-key navigation moves focus +/- 1 (horizontal) and +/- 7 (vertical).
 *   - Home / End snap to the edges of the current row.
 *   - Enter / Space invoke `onDaySelect` with the DST-proof YYYY-MM-DD.
 *   - Visits outside the rendered month are silently dropped.
 */
describe("CalendarGrid — month math", () => {
  it("renders 31 day cells for a 31-day month", () => {
    render(<CalendarGrid year={2026} month={1} visits={[]} />);
    // Buttons are the only clickable cells; pads use <div role=gridcell aria-hidden>.
    const dayButtons = screen.getAllByRole("gridcell").filter(
      (el) => el.tagName === "BUTTON",
    );
    expect(dayButtons).toHaveLength(31);
  });

  it("renders 30 day cells for April (30-day month)", () => {
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const dayButtons = screen.getAllByRole("gridcell").filter(
      (el) => el.tagName === "BUTTON",
    );
    expect(dayButtons).toHaveLength(30);
  });

  it("renders 28 day cells for a non-leap February", () => {
    render(<CalendarGrid year={2025} month={2} visits={[]} />);
    const dayButtons = screen.getAllByRole("gridcell").filter(
      (el) => el.tagName === "BUTTON",
    );
    expect(dayButtons).toHaveLength(28);
  });

  it("renders 29 day cells for a leap-year February", () => {
    render(<CalendarGrid year={2024} month={2} visits={[]} />);
    const dayButtons = screen.getAllByRole("gridcell").filter(
      (el) => el.tagName === "BUTTON",
    );
    expect(dayButtons).toHaveLength(29);
  });
});

describe("CalendarGrid — Monday-first layout", () => {
  it("renders weekday headers in Danish Monday-first order", () => {
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const headers = screen.getAllByRole("columnheader").map((h) => h.textContent);
    expect(headers).toEqual(["Ma", "Ti", "On", "To", "Fr", "Lø", "Sø"]);
  });
});

describe("CalendarGrid — roving tabindex", () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(2026, 3, 21, 12, 0, 0)); // 21 April 2026 local noon
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("only the focused day (today) has tabindex=0 initially", () => {
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const dayButtons = screen
      .getAllByRole("gridcell")
      .filter((el) => el.tagName === "BUTTON") as HTMLButtonElement[];
    const tabbable = dayButtons.filter((b) => b.tabIndex === 0);
    expect(tabbable).toHaveLength(1);
    expect(tabbable[0].getAttribute("data-day")).toBe("21");
  });

  it("defaults focused day to 1 when the rendered month is not the current month", () => {
    render(<CalendarGrid year={2027} month={6} visits={[]} />);
    const dayButtons = screen
      .getAllByRole("gridcell")
      .filter((el) => el.tagName === "BUTTON") as HTMLButtonElement[];
    const tabbable = dayButtons.filter((b) => b.tabIndex === 0);
    expect(tabbable).toHaveLength(1);
    expect(tabbable[0].getAttribute("data-day")).toBe("1");
  });
});

describe("CalendarGrid — keyboard navigation", () => {
  beforeEach(() => {
    // Real timers — queueMicrotask + userEvent need the real scheduler. Pin
    // the Date via a spy instead, so the initial focus is deterministic.
    vi.setSystemTime(new Date(2026, 3, 21, 12, 0, 0));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("ArrowRight moves focus to the next day", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{ArrowRight}");
    const target = screen.getByRole("gridcell", { name: /22\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("ArrowLeft moves focus to the previous day", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{ArrowLeft}");
    const target = screen.getByRole("gridcell", { name: /20\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("ArrowDown moves focus forward by 7 days (next week)", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{ArrowDown}");
    const target = screen.getByRole("gridcell", { name: /28\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("ArrowUp moves focus backward by 7 days (previous week)", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{ArrowUp}");
    const target = screen.getByRole("gridcell", { name: /14\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("Home snaps focus to the Monday of the current row", async () => {
    // Tuesday 21 April 2026 → Monday in that row is 20 April.
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{Home}");
    const target = screen.getByRole("gridcell", { name: /20\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("End snaps focus to the Sunday of the current row", async () => {
    // Tuesday 21 April 2026 → Sunday in that row is 26 April.
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{End}");
    const target = screen.getByRole("gridcell", { name: /26\.04\.2026/ });
    expect(target).toHaveFocus();
  });

  it("clamps ArrowLeft at day 1 (does not wrap into previous month)", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const startCell = screen.getByRole("gridcell", { name: /01\.04\.2026/ });
    startCell.focus();
    await user.keyboard("{ArrowLeft}");
    expect(startCell).toHaveFocus();
  });

  it("clamps ArrowRight at the last day of the month", async () => {
    const user = userEvent.setup();
    render(<CalendarGrid year={2026} month={4} visits={[]} />);
    const lastCell = screen.getByRole("gridcell", { name: /30\.04\.2026/ });
    lastCell.focus();
    await user.keyboard("{ArrowRight}");
    expect(lastCell).toHaveFocus();
  });
});

describe("CalendarGrid — onDaySelect invocation", () => {
  beforeEach(() => {
    vi.setSystemTime(new Date(2026, 3, 21, 12, 0, 0));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("click invokes onDaySelect with the DST-proof YYYY-MM-DD string", async () => {
    const onDaySelect = vi.fn();
    const user = userEvent.setup();
    render(
      <CalendarGrid year={2026} month={4} visits={[]} onDaySelect={onDaySelect} />,
    );
    await user.click(screen.getByRole("gridcell", { name: /21\.04\.2026/ }));
    expect(onDaySelect).toHaveBeenCalledTimes(1);
    expect(onDaySelect).toHaveBeenCalledWith("2026-04-21");
  });

  it("Enter key selects the focused day", async () => {
    const onDaySelect = vi.fn();
    const user = userEvent.setup();
    render(
      <CalendarGrid year={2026} month={4} visits={[]} onDaySelect={onDaySelect} />,
    );
    const cell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    cell.focus();
    await user.keyboard("{Enter}");
    expect(onDaySelect).toHaveBeenCalledWith("2026-04-21");
  });

  it("Space key selects the focused day", async () => {
    const onDaySelect = vi.fn();
    const user = userEvent.setup();
    render(
      <CalendarGrid year={2026} month={4} visits={[]} onDaySelect={onDaySelect} />,
    );
    const cell = screen.getByRole("gridcell", { name: /21\.04\.2026/ });
    cell.focus();
    await user.keyboard(" ");
    expect(onDaySelect).toHaveBeenCalledWith("2026-04-21");
  });

  it("emits the ISO date even on DST-boundary days (no Date math)", async () => {
    const onDaySelect = vi.fn();
    const user = userEvent.setup();
    // March 2026 — Denmark springs forward on 29 March.
    render(
      <CalendarGrid year={2026} month={3} visits={[]} onDaySelect={onDaySelect} />,
    );
    await user.click(screen.getByRole("gridcell", { name: /29\.03\.2026/ }));
    expect(onDaySelect).toHaveBeenCalledWith("2026-03-29");
  });
});

describe("CalendarGrid — visit bucketing", () => {
  it("silently drops visits outside the rendered month", () => {
    render(
      <CalendarGrid
        year={2026}
        month={4}
        visits={[
          // Out-of-month visit.
          {
            id: "v1",
            scheduledFor: "2026-05-02T09:00:00Z",
            status: "scheduled",
          },
        ]}
      />,
    );
    // No cell should carry the "afhentning" count fragment in its label.
    const anyWithCount = screen
      .getAllByRole("gridcell")
      .filter((el) => el.tagName === "BUTTON")
      .find((el) => /afhentning/i.test(el.getAttribute("aria-label") ?? ""));
    expect(anyWithCount).toBeUndefined();
  });

  it("shows the count in the aria-label for days that have visits", () => {
    render(
      <CalendarGrid
        year={2026}
        month={4}
        visits={[
          {
            id: "v1",
            scheduledFor: "2026-04-22T09:00:00Z",
            status: "scheduled",
          },
          {
            id: "v2",
            scheduledFor: "2026-04-22T13:00:00Z",
            status: "approved",
          },
        ]}
      />,
    );
    const cell = screen.getByRole("gridcell", { name: /22\.04\.2026/ });
    expect(cell.getAttribute("aria-label")).toMatch(/2 afhentninger/);
  });

  it("uses singular 'afhentning' when the day has exactly one visit", () => {
    render(
      <CalendarGrid
        year={2026}
        month={4}
        visits={[
          {
            id: "v1",
            scheduledFor: "2026-04-22T09:00:00Z",
            status: "scheduled",
          },
        ]}
      />,
    );
    const cell = screen.getByRole("gridcell", { name: /22\.04\.2026/ });
    expect(cell.getAttribute("aria-label")).toMatch(/1 afhentning(?!er)/);
  });
});
