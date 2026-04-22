import type { NavSection } from "./nav-config";

/**
 * One link in a breadcrumb trail.
 */
export interface Crumb {
  /** Display label (Danish). */
  label: string;
  /** Target route. Empty string means the crumb is inert (e.g. a leaf page). */
  href: string;
}

/**
 * Hand-curated label map keyed by exact path segment. We keep it small and
 * explicit rather than auto-humanising (`/alarms` → "Alarms") because the
 * Danish labels and the URL slugs don't map 1:1.
 */
const SEGMENT_LABELS: Record<string, string> = {
  store: "Butik",
  regional: "Region",
  hq: "Hovedkontor",
  drs: "DRS",
  today: "I dag",
  alarms: "Alarmer",
  pickups: "Afhentninger",
  kpi: "KPI'er",
  staff: "Personale",
  approvals: "Godkendelser",
  notifications: "Notifikationer",
  settings: "Indstillinger",
  stores: "Butikker",
  chains: "Kæder",
  regions: "Regioner",
  escalations: "Eskaleringer",
  reports: "Rapporter",
  cases: "Sager",
  rvm: "RVM-fejl",
  admin: "Administration",
  users: "Brugere",
  tenants: "Tenants",
  audit: "Audit",
};

const SECTION_ROOT_LABEL: Record<NavSection, string> = {
  store: "Butik",
  regional: "Region",
  hq: "Hovedkontor",
  drs: "DRS",
};

/**
 * Compute the breadcrumb trail for the given pathname in the given section.
 *
 * The first crumb is always the section root; subsequent crumbs follow the
 * path segments, converting each to a Danish label via {@link SEGMENT_LABELS}.
 * Segments that look like ids (all digits, GUID shape) are dropped so we
 * don't show "Butikker / STORE-001".
 *
 * @param pathname - Value from `usePathname()` — must start with `/`.
 * @param section - The active nav section.
 */
export function computeBreadcrumbs(pathname: string, section: NavSection): readonly Crumb[] {
  const segments = pathname.split("/").filter(Boolean);
  // First segment is the section root (store/regional/hq/drs) — we handle it
  // explicitly so label + href stay aligned even when the user is on the
  // section landing page.
  const out: Crumb[] = [
    { label: SECTION_ROOT_LABEL[section], href: `/${section}` },
  ];
  let accumulated = `/${section}`;
  for (let i = 1; i < segments.length; i++) {
    const seg = segments[i];
    if (looksLikeId(seg)) continue;
    accumulated += `/${seg}`;
    out.push({
      label: SEGMENT_LABELS[seg] ?? humanise(seg),
      // Leaf crumb is inert — useRouter can't navigate to a URL that's the
      // one we're already on, and the crumb is presented as plain text.
      href: i === segments.length - 1 ? "" : accumulated,
    });
  }
  return out;
}

/**
 * Returns true for segments that are data identifiers rather than route
 * labels — digits, GUIDs, short slugs like `STORE-001`.
 */
function looksLikeId(segment: string): boolean {
  if (/^\d+$/.test(segment)) return true;
  if (/^[A-Z]{2,}-\d+$/.test(segment)) return true;
  if (/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(segment)) return true;
  return false;
}

/**
 * Best-effort humaniser for unmapped segments. Splits on `-` + title-cases
 * each word. Rarely used in practice — every route we ship should be in
 * `SEGMENT_LABELS`.
 */
function humanise(slug: string): string {
  return slug
    .split("-")
    .map((w) => (w.length === 0 ? w : w[0].toUpperCase() + w.slice(1)))
    .join(" ");
}
