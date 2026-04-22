"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import clsx from "clsx";
import { useMemo } from "react";
import { useTokenClaims } from "@/lib/auth/use-auth";
import { useUnreadCount } from "@/hooks/use-notifications";
import { navForSection, type NavItem, type NavSection } from "@/lib/shell/nav-config";
import { NavIcon } from "./NavIcon";

/**
 * Props for {@link NavSidebar}.
 */
export interface NavSidebarProps {
  /** The active section — drives which nav groups render. */
  section: NavSection;
  /**
   * Called when a nav item is activated. The mobile drawer uses this to
   * auto-close after selection; the desktop sidebar leaves it unset.
   */
  onNavigate?: () => void;
  /** Optional className to control outer layout (fixed-width on desktop, full-width in drawer). */
  className?: string;
}

/**
 * Left-hand navigation sidebar rendered inside `AppShell` (and reused by the
 * mobile drawer). Pulls groups + items from `navForSection`, applies the
 * claim-based filter, resolves badge counts, and highlights the item whose
 * `href` best matches the current pathname.
 *
 * Active-state matching rules:
 *   - Exact match (e.g. `/store/alarms` on `/store/alarms`) always wins.
 *   - Prefix match (`/store/staff/ABC123` matching the `/store/staff` item)
 *     wins over less specific items.
 *   - The section root (`/store`) only matches the bare `/store` path — this
 *     prevents "I dag" from staying highlighted once the user drills into
 *     sub-pages.
 */
export function NavSidebar({ section, onNavigate, className }: NavSidebarProps) {
  const claims = useTokenClaims();
  const pathname = usePathname() ?? "/";
  const groups = useMemo(() => navForSection(section, claims), [section, claims]);
  const { data: unread } = useUnreadCount();

  const badgeLookup: Record<NonNullable<NavItem["badgeKey"]>, number> = {
    unread: unread ?? 0,
    // Back-end hooks for these counters will be added in their own tasks;
    // we surface the keys here so the layout + a11y don't need to change.
    escalations: 0,
    approvals: 0,
  };

  const activeHref = useMemo(() => pickActiveHref(pathname, groups), [pathname, groups]);

  return (
    <aside
      aria-label="Sidepanel"
      className={clsx(
        "flex h-full flex-col border-r border-drs-gray-light/50 bg-white",
        className,
      )}
    >
      <SidebarBrand section={section} />

      <nav aria-label="Hovednavigation" className="flex-1 overflow-y-auto px-3 py-4">
        {groups.map((group) => (
          <div key={group.title} className="mb-6 last:mb-0">
            <h2 className="px-2 pb-2 text-[11px] font-semibold uppercase tracking-wider text-drs-gray-light">
              {group.title}
            </h2>
            <ul className="flex flex-col gap-1">
              {group.items.map((item) => {
                const active = item.href === activeHref;
                const badge = item.badgeKey ? badgeLookup[item.badgeKey] : 0;
                return (
                  <li key={item.id}>
                    <Link
                      href={item.href}
                      onClick={onNavigate}
                      aria-current={active ? "page" : undefined}
                      className={clsx(
                        "group flex items-center gap-3 rounded-drs px-3 py-2 text-sm transition",
                        "focus:outline-none focus-visible:ring-2 focus-visible:ring-drs-green",
                        active
                          ? "bg-drs-green/10 text-drs-green-dark"
                          : "text-drs-gray hover:bg-drs-green/5 hover:text-drs-green-dark",
                      )}
                    >
                      <span
                        className={clsx(
                          "flex h-5 w-5 items-center justify-center",
                          active ? "text-drs-green-dark" : "text-drs-gray-light group-hover:text-drs-green-dark",
                        )}
                      >
                        <NavIcon name={item.icon} size={18} />
                      </span>
                      <span className="flex-1 truncate">{item.label}</span>
                      {item.badgeKey && badge > 0 && (
                        <span
                          aria-label={`${badge} ${badgeLabel(item.badgeKey)}`}
                          className="inline-flex min-w-[20px] items-center justify-center rounded-full bg-drs-green px-2 py-0.5 text-[11px] font-bold leading-none text-white"
                        >
                          {badge > 99 ? "99+" : badge}
                        </span>
                      )}
                    </Link>
                  </li>
                );
              })}
            </ul>
          </div>
        ))}
      </nav>
    </aside>
  );
}

/** Brand block at the top of the sidebar — logo mark + section label. */
function SidebarBrand({ section }: { section: NavSection }) {
  const label =
    section === "store"
      ? "Butik"
      : section === "regional"
        ? "Distrikt"
        : section === "hq"
          ? "Hovedkontor"
          : "DRS";
  return (
    <div className="flex items-center gap-3 border-b border-drs-gray-light/50 px-5 py-5">
      <div
        aria-hidden
        className="flex h-8 w-8 items-center justify-center rounded-drs bg-drs-green text-sm font-bold text-white"
      >
        VP
      </div>
      <div className="flex flex-col">
        <span className="font-display text-base font-semibold leading-tight text-drs-green-dark">
          Vores Pant
        </span>
        <span className="text-xs text-drs-gray-light">{label}</span>
      </div>
    </div>
  );
}

/**
 * Pick the nav href that best matches the current pathname. Exact match wins;
 * otherwise the longest prefix match wins. Exported from the file for tests.
 */
export function pickActiveHref(
  pathname: string,
  groups: readonly { items: readonly NavItem[] }[],
): string | null {
  const items = groups.flatMap((g) => g.items);
  let best: { href: string; score: number } | null = null;
  for (const item of items) {
    if (item.href === pathname) return item.href;
    // Prefix match requires the next character in pathname to be `/` or nothing
    // so `/store` doesn't eagerly match `/store-admin`.
    if (pathname.startsWith(item.href)) {
      const next = pathname.charAt(item.href.length);
      if (next === "" || next === "/") {
        const score = item.href.length;
        if (!best || score > best.score) best = { href: item.href, score };
      }
    }
  }
  return best?.href ?? null;
}

function badgeLabel(key: NonNullable<NavItem["badgeKey"]>): string {
  if (key === "unread") return "ulæste notifikationer";
  if (key === "escalations") return "eskaleringer";
  if (key === "approvals") return "godkendelser";
  return "notifikationer";
}
