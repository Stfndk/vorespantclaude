import type { TokenClaims } from "@/lib/auth/token-claims";
import {
  canAccessDrs,
  canAccessHq,
  canAccessRegional,
  canAccessStore,
  hasAnyAppRole,
  storeRoleAtLeast,
} from "@/lib/auth/role-guards";

/**
 * Which top-level section of the portal is currently active. Drives the
 * NavSidebar's item list and the TopBar's breadcrumb root.
 */
export type NavSection = "store" | "regional" | "hq" | "drs";

/**
 * One item in the side navigation. Items that don't pass their `when`
 * predicate are filtered out client-side (and the server refuses them on
 * direct URL access).
 */
export interface NavItem {
  /** Stable id, used as React key and in the active-state lookup. */
  id: string;
  /** Route to navigate to when the item is clicked. */
  href: string;
  /** Danish label shown to users. */
  label: string;
  /** Short icon name — resolved in `<NavIcon name=... />` to an inline SVG. */
  icon: NavIconName;
  /**
   * Optional predicate against the active account's claims. When absent,
   * every signed-in user in the section sees the item.
   */
  when?: (claims: TokenClaims | null) => boolean;
  /**
   * Optional count badge (e.g. open escalations). `null` hides the badge;
   * a number renders it. Computed at render time by the sidebar, not baked in.
   */
  badgeKey?: "unread" | "escalations" | "approvals" | null;
}

/**
 * One group of nav items under a section header. Groups let us chunk the
 * nav into "Drift" vs. "Administration" etc. exactly as the SCR-040 design
 * shows.
 */
export interface NavGroup {
  /** Section header label. */
  title: string;
  /** Items in the group — filtered in-place by the active user's claims. */
  items: readonly NavItem[];
}

/** Known icon names — kept narrow so the Icon registry stays in sync. */
export type NavIconName =
  | "home"
  | "alert-circle"
  | "calendar"
  | "chart"
  | "users"
  | "settings"
  | "building"
  | "layers"
  | "map-pin"
  | "zap"
  | "file-text"
  | "bell"
  | "shield"
  | "wrench"
  | "inbox"
  | "check-circle";

// ---- section configurations -----------------------------------------------

const STORE_NAV: readonly NavGroup[] = [
  {
    title: "Drift",
    items: [
      { id: "store-today", href: "/store", label: "I dag", icon: "home" },
      { id: "store-alarms", href: "/store/alarms", label: "Alarmer", icon: "alert-circle" },
      { id: "store-pickups", href: "/store/pickups", label: "Afhentninger", icon: "calendar" },
      { id: "store-kpi", href: "/store/kpi", label: "KPI'er", icon: "chart" },
    ],
  },
  {
    title: "Administration",
    items: [
      {
        id: "store-staff",
        href: "/store/staff",
        label: "Personale",
        icon: "users",
        // Only Butikschef+ can see staff management.
        when: (c) => storeRoleAtLeast(c, "Butikschef"),
      },
      {
        id: "store-approvals",
        href: "/store/approvals",
        label: "Godkendelser",
        icon: "inbox",
        when: (c) => storeRoleAtLeast(c, "Butikschef"),
        badgeKey: "approvals",
      },
      {
        id: "store-notifications",
        href: "/store/notifications",
        label: "Notifikationer",
        icon: "bell",
        badgeKey: "unread",
      },
      { id: "store-settings", href: "/store/settings", label: "Indstillinger", icon: "settings" },
    ],
  },
];

const REGIONAL_NAV: readonly NavGroup[] = [
  {
    title: "Region",
    items: [
      { id: "regional-overview", href: "/regional", label: "Oversigt", icon: "map-pin" },
      { id: "regional-stores", href: "/regional/stores", label: "Butikker", icon: "building" },
      {
        id: "regional-pickups",
        href: "/regional/pickups",
        label: "Afhentnings-plan",
        icon: "calendar",
      },
      { id: "regional-kpi", href: "/regional/kpi", label: "KPI'er", icon: "chart" },
      {
        id: "regional-escalations",
        href: "/regional/escalations",
        label: "Eskaleringer",
        icon: "zap",
        badgeKey: "escalations",
      },
    ],
  },
  {
    title: "Rapportering",
    items: [
      { id: "regional-reports", href: "/regional/reports", label: "Rapporter", icon: "file-text" },
      {
        id: "regional-notifications",
        href: "/regional/notifications",
        label: "Notifikationer",
        icon: "bell",
        badgeKey: "unread",
      },
    ],
  },
];

const HQ_NAV: readonly NavGroup[] = [
  {
    title: "Indsigt",
    items: [
      { id: "hq-overview", href: "/hq", label: "Oversigt", icon: "chart" },
      { id: "hq-chains", href: "/hq/chains", label: "Kæder", icon: "layers" },
      { id: "hq-regions", href: "/hq/regions", label: "Regioner", icon: "map-pin" },
      { id: "hq-stores", href: "/hq/stores", label: "Butikker", icon: "building" },
    ],
  },
  {
    title: "Tilsyn",
    items: [
      {
        id: "hq-approvals",
        href: "/hq/approvals",
        label: "Godkendelser",
        icon: "inbox",
        // KS + TSG handle approvals; Finance only sees them read-only via /hq/reports.
        when: (c) => hasAnyAppRole(c, ["KS", "TSG"]) || storeRoleAtLeast(c, "Hovedkontor"),
        badgeKey: "approvals",
      },
      {
        id: "hq-cases",
        href: "/hq/cases",
        label: "Sager",
        icon: "alert-circle",
        when: (c) => hasAnyAppRole(c, ["KS", "TSG"]),
      },
    ],
  },
  {
    title: "Rapportering",
    items: [
      { id: "hq-reports", href: "/hq/reports", label: "Rapporter", icon: "file-text" },
      {
        id: "hq-notifications",
        href: "/hq/notifications",
        label: "Notifikationer",
        icon: "bell",
        badgeKey: "unread",
      },
    ],
  },
];

const DRS_NAV: readonly NavGroup[] = [
  {
    title: "Drift",
    items: [
      { id: "drs-overview", href: "/drs", label: "Overblik", icon: "home" },
      {
        id: "drs-cases",
        href: "/drs/cases",
        label: "Sager",
        icon: "alert-circle",
        when: (c) => hasAnyAppRole(c, ["KS", "TSG"]),
      },
      {
        id: "drs-rvm",
        href: "/drs/rvm",
        label: "RVM-fejl",
        icon: "wrench",
        when: (c) => hasAnyAppRole(c, ["TSG"]),
      },
    ],
  },
  {
    title: "Administration",
    items: [
      {
        id: "drs-users",
        href: "/drs/admin/users",
        label: "Brugere",
        icon: "users",
        when: (c) => hasAnyAppRole(c, ["IT"]),
      },
      {
        id: "drs-tenants",
        href: "/drs/admin/tenants",
        label: "Tenants",
        icon: "shield",
        when: (c) => hasAnyAppRole(c, ["IT"]),
      },
      {
        id: "drs-audit",
        href: "/drs/admin/audit",
        label: "Audit",
        icon: "check-circle",
        when: (c) => hasAnyAppRole(c, ["IT", "Finance"]),
      },
    ],
  },
];

const SECTION_NAV: Record<NavSection, readonly NavGroup[]> = {
  store: STORE_NAV,
  regional: REGIONAL_NAV,
  hq: HQ_NAV,
  drs: DRS_NAV,
};

/**
 * Return the navigation groups for the given section, filtered to only the
 * items the current user is permitted to see. Empty groups are dropped so
 * the sidebar never renders a lonely section header.
 */
export function navForSection(
  section: NavSection,
  claims: TokenClaims | null,
): readonly NavGroup[] {
  return SECTION_NAV[section]
    .map((group) => ({
      ...group,
      items: group.items.filter((item) => !item.when || item.when(claims)),
    }))
    .filter((group) => group.items.length > 0);
}

/**
 * Return the list of sections the given claims are permitted to see. Used by
 * the section switcher in the TopBar (for users who belong to multiple
 * sections — e.g. a Distriktchef can jump between /store/<their store> and
 * /regional).
 */
export function sectionsForClaims(claims: TokenClaims | null): readonly NavSection[] {
  const out: NavSection[] = [];
  if (canAccessStore(claims)) out.push("store");
  if (canAccessRegional(claims)) out.push("regional");
  if (canAccessHq(claims)) out.push("hq");
  if (canAccessDrs(claims)) out.push("drs");
  return out;
}
