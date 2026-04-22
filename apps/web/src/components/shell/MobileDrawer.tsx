"use client";

import { useEffect, useRef } from "react";
import clsx from "clsx";
import { NavSidebar } from "./NavSidebar";
import type { NavSection } from "@/lib/shell/nav-config";

/**
 * Props for {@link MobileDrawer}.
 */
export interface MobileDrawerProps {
  /** Section drives which nav items render. */
  section: NavSection;
  /** Open-state driven by the hamburger button. */
  open: boolean;
  /** Close callback wired to the overlay, the Escape key, and link clicks. */
  onClose: () => void;
}

/**
 * Off-canvas navigation drawer for viewports below the sidebar breakpoint.
 *
 * Behaviour:
 *   - Hidden from the accessibility tree when closed (`aria-hidden` + `tabIndex={-1}`
 *     on the dialog).
 *   - Locks body scroll while open — prevents double-scroll inside the drawer.
 *   - Closes on Escape, on overlay click, and on any nav-item click (the
 *     sidebar calls back via `onNavigate`).
 *   - Focus trap is kept deliberately simple (first focusable receives focus
 *     on open); the drawer is short enough that a full focus trap would add
 *     complexity we don't need yet.
 */
export function MobileDrawer({ section, open, onClose }: MobileDrawerProps) {
  const panelRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!open) return;
    const prev = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
    };
    document.addEventListener("keydown", onKey);

    // Focus the first interactive element inside the panel so keyboard users
    // land in the drawer content rather than behind it.
    const first = panelRef.current?.querySelector<HTMLElement>(
      "a, button, [tabindex]:not([tabindex='-1'])",
    );
    first?.focus();

    return () => {
      document.body.style.overflow = prev;
      document.removeEventListener("keydown", onKey);
    };
  }, [open, onClose]);

  return (
    <div
      aria-hidden={!open}
      className={clsx(
        "fixed inset-0 z-40 lg:hidden",
        open ? "pointer-events-auto" : "pointer-events-none",
      )}
    >
      <div
        className={clsx(
          "absolute inset-0 bg-drs-gray/40 transition-opacity",
          open ? "opacity-100" : "opacity-0",
        )}
        onClick={onClose}
        aria-hidden
      />
      <div
        ref={panelRef}
        role="dialog"
        aria-label="Navigation"
        aria-modal={open}
        className={clsx(
          "absolute left-0 top-0 h-full w-[280px] max-w-[85%] bg-white shadow-xl transition-transform",
          open ? "translate-x-0" : "-translate-x-full",
        )}
      >
        <NavSidebar section={section} onNavigate={onClose} />
      </div>
    </div>
  );
}
