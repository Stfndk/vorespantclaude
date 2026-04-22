"use client";

import { usePathname } from "next/navigation";
import clsx from "clsx";
import { Breadcrumbs } from "./Breadcrumbs";
import { ContextSwitcher } from "./ContextSwitcher";
import { UserMenu } from "./UserMenu";
import { UnreadBadge } from "@/components/notifications/UnreadBadge";
import { computeBreadcrumbs } from "@/lib/shell/breadcrumbs";
import type { NavSection } from "@/lib/shell/nav-config";

/**
 * Props for {@link TopBar}.
 */
export interface TopBarProps {
  /** Active section — drives the notifications badge route + context switcher visibility. */
  section: NavSection;
  /** Click handler for the hamburger button that opens the mobile drawer. */
  onOpenDrawer: () => void;
}

/**
 * Persistent top bar rendered above the main content in `AppShell`.
 *
 * Contents (left → right):
 *   - Hamburger button (mobile only) that opens the {@link MobileDrawer}.
 *   - Breadcrumb trail computed from the current path.
 *   - `ContextSwitcher` when the user has multi-scope access.
 *   - `UnreadBadge` + `UserMenu`.
 *
 * The bar is `sticky top-0` so it stays visible when the main content scrolls,
 * matching the approved SCR-070 / SCR-040 designs.
 */
export function TopBar({ section, onOpenDrawer }: TopBarProps) {
  const pathname = usePathname() ?? `/${section}`;
  const crumbs = computeBreadcrumbs(pathname, section);
  const notificationsHref = notificationsHrefFor(section);

  return (
    <header
      className={clsx(
        "sticky top-0 z-30 flex h-16 items-center gap-3 border-b border-drs-gray-light/50 bg-white px-4 shadow-sm",
        "lg:px-6",
      )}
    >
      <button
        type="button"
        onClick={onOpenDrawer}
        aria-label="Åbn navigation"
        className={clsx(
          "inline-flex h-10 w-10 items-center justify-center rounded-drs text-drs-gray",
          "hover:bg-drs-green/10 focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
          "lg:hidden",
        )}
      >
        <HamburgerIcon />
      </button>

      <div className="flex-1 overflow-hidden">
        <Breadcrumbs crumbs={crumbs} />
      </div>

      <div className="hidden sm:block">
        <ContextSwitcher section={section} />
      </div>

      <UnreadBadge href={notificationsHref} />
      <UserMenu />
    </header>
  );
}

/**
 * Decide which `/notifications` route the unread badge should point to. Each
 * section mounts its own inbox (different scope), so the badge's destination
 * follows the active section.
 */
function notificationsHrefFor(section: NavSection): string {
  if (section === "store") return "/store/notifications";
  if (section === "regional") return "/regional/notifications";
  if (section === "hq") return "/hq/notifications";
  // `/drs` does not currently have a notifications surface; route back to the
  // section overview to avoid a 404.
  return "/drs";
}

function HamburgerIcon() {
  return (
    <svg
      aria-hidden
      width="22"
      height="22"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d="M4 6h16" />
      <path d="M4 12h16" />
      <path d="M4 18h16" />
    </svg>
  );
}
