"use client";

import { useState, type ReactNode } from "react";
import clsx from "clsx";
import { NavSidebar } from "./NavSidebar";
import { TopBar } from "./TopBar";
import { MobileDrawer } from "./MobileDrawer";
import { Toaster } from "./Toaster";
import type { NavSection } from "@/lib/shell/nav-config";

/**
 * Props for {@link AppShell}.
 */
export interface AppShellProps {
  /** Active section — drives nav visibility, breadcrumb root, and ContextSwitcher. */
  section: NavSection;
  /** Route group children rendered inside the main column. */
  children: ReactNode;
}

/**
 * Global application shell: fixed 240px sidebar + top bar + scrollable main
 * region. Responsive: below the `lg` breakpoint (1024px) the sidebar collapses
 * into an off-canvas drawer opened via the top bar's hamburger.
 *
 * Keyboard flow:
 *   1. Skip link (`#main`) — first tab stop; jumps past the nav to the main.
 *   2. Nav sidebar — all items focusable in document order.
 *   3. Top bar controls (drawer toggle, context switcher, notifications, user menu).
 *   4. Main content region.
 *
 * The skip link honours WCAG 2.4.1 (Bypass Blocks) — without it, every keyboard
 * user has to tab through every nav item to reach the page body.
 */
export function AppShell({ section, children }: AppShellProps) {
  const [drawerOpen, setDrawerOpen] = useState(false);

  return (
    <div className="flex min-h-screen flex-col bg-[#f5f5f3] text-drs-gray">
      <a
        href="#main"
        className={clsx(
          "sr-only focus:not-sr-only",
          "fixed left-4 top-4 z-50 rounded-drs bg-drs-green-dark px-4 py-2 text-sm font-medium text-white",
          "focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
        )}
      >
        Spring til indhold
      </a>

      <div className="flex flex-1">
        <div className="hidden lg:block lg:w-60 lg:flex-shrink-0">
          <div className="sticky top-0 h-screen">
            <NavSidebar section={section} className="h-full" />
          </div>
        </div>

        <MobileDrawer
          section={section}
          open={drawerOpen}
          onClose={() => setDrawerOpen(false)}
        />

        <div className="flex min-w-0 flex-1 flex-col">
          <TopBar section={section} onOpenDrawer={() => setDrawerOpen(true)} />
          <main
            id="main"
            tabIndex={-1}
            className="flex-1 focus:outline-none"
          >
            {children}
          </main>
        </div>
      </div>

      <Toaster />
    </div>
  );
}
