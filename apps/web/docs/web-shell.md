# Web shell — navigation, layout, and role guards

This document describes the global shell that wraps every authenticated surface
of the Vores Pant web portal. The shell lives under
`apps/web/src/components/shell/` and is composed by the four route-group
layouts in `app/(store|regional|hq|drs)/layout.tsx`.

It covers:

- How the shell is assembled (components, providers, layering).
- How section visibility and page gating are driven by Entra claims.
- How to add a new section, nav item, or section-scoped page.
- Responsive behaviour and accessibility notes.

## Overview

```
                        ┌───────────────────────────────────┐
                        │  app/layout.tsx                   │
                        │   └─ <AppProviders persona="store"> (default)
                        │        ├─ (store)/layout.tsx ← RequireAuth + AppShell
                        │        ├─ (regional)/layout.tsx
                        │        ├─ (hq)/layout.tsx
                        │        └─ (drs)/layout.tsx ← nested <AppProviders persona="staff">
                        └───────────────────────────────────┘
```

`AppShell` is a client component made up of `NavSidebar`, `TopBar`,
`MobileDrawer`, and `Toaster`. The sidebar source-of-truth is `nav-config.ts`;
the top bar derives breadcrumbs from `breadcrumbs.ts`.

## Building blocks

| File | Role |
|------|------|
| `src/lib/shell/nav-config.ts` | Per-section nav taxonomy + `navForSection(section, claims)` + `sectionsForClaims(claims)` |
| `src/lib/shell/breadcrumbs.ts` | `computeBreadcrumbs(pathname, section)` with Danish segment labels |
| `src/lib/auth/role-guards.ts` | `canAccessStore/Regional/Hq/Drs`, `hasAnyAppRole`, `storeRoleAtLeast` |
| `src/lib/auth/RequireAuth.tsx` | Client-side guard with optional `predicate` prop |
| `src/components/shell/NavSidebar.tsx` | 240px sidebar with grouped nav + active state + badges |
| `src/components/shell/MobileDrawer.tsx` | Off-canvas drawer below `lg` (1024px); reuses `NavSidebar` |
| `src/components/shell/TopBar.tsx` | Breadcrumbs + ContextSwitcher + UnreadBadge + UserMenu + hamburger |
| `src/components/shell/ContextSwitcher.tsx` | Store / region / chain picker for multi-scope users |
| `src/components/shell/UserMenu.tsx` | Avatar + display name + `Log ud` dropdown |
| `src/components/shell/Breadcrumbs.tsx` | `<nav aria-label="Brødkrumme">` renderer for crumbs |
| `src/components/shell/NavIcon.tsx` | Inline-SVG icon registry keyed on `NavIconName` |
| `src/components/shell/Toaster.tsx` | Sonner wrapper with DRS token styling |
| `src/components/shell/AppShell.tsx` | The compositional root |
| `src/stores/active-context.ts` | Zustand store for active store/region/chain, persisted to `localStorage` |

## Section and role matrix

| Section | Route prefix | Access predicate | Example roles |
|---------|--------------|------------------|---------------|
| Butik | `/store/**` | `canAccessStore` | Butiksmedarbejder, Butikschef, Købmand, Distriktchef, Hovedkontor |
| Region | `/regional/**` | `canAccessRegional` | Distriktchef, Hovedkontor |
| Hovedkontor | `/hq/**` | `canAccessHq` | Hovedkontor (store persona) OR any staff app role |
| DRS | `/drs/**` | `canAccessDrs` | TSG, IT |

Page-level guards refine access within a section — for example
`/store/approvals` wraps itself in `<RequireAuth predicate={(c) => storeRoleAtLeast(c, "Butikschef")}>`,
so a Butiksmedarbejder who knows the URL still bounces to
`/onboarding-required`.

## Adding a new nav item

1. Edit `src/lib/shell/nav-config.ts`:
   - Add the `NavItem` to the correct `NavGroup` under the right section.
   - Supply an `icon` from `NavIconName`. If none fits, add a new icon to
     `NavIconName` **and** the switch in `NavIcon.tsx`.
   - Set `when` to a predicate on `TokenClaims` if the item is role-scoped.
   - Set `badgeKey` if the nav item needs a live counter.
2. Add a matching page under `app/(section)/section/...`.
3. Add a Danish label for any new URL segment to `SEGMENT_LABELS` in
   `src/lib/shell/breadcrumbs.ts`.
4. If the page needs page-level role gating beyond the section layout, wrap
   its body in `<RequireAuth predicate={...}>`.

## Adding a new section

Sections are defined as a `NavSection` literal plus a route group plus a layout:

1. Add the literal (e.g. `"finance"`) to `NavSection` in `nav-config.ts`.
2. Add a `SECTION_NAV` entry with the nav groups and an entry in
   `SECTION_ROOT_LABEL` + `SEGMENT_LABELS`.
3. Add a `canAccessFinance` function in `role-guards.ts` and include it in
   `sectionsForClaims`.
4. Create `app/(finance)/layout.tsx` using `<RequireAuth predicate>` + `<AppShell section="finance">`.
5. If the section needs the workforce tenant, nest `<AppProviders persona="staff">`
   inside the layout (mirroring `(drs)/layout.tsx`).

## Responsive behaviour

- **≥ 1024px (`lg`)** — sidebar renders fixed at 240px; drawer is hidden.
- **< 1024px** — sidebar hidden; hamburger in the top bar opens the
  `MobileDrawer` (same content, off-canvas). The drawer closes on:
  - Escape
  - overlay click
  - nav-item click (via `onNavigate` callback)
- Breadcrumbs truncate individual segments at 220px to prevent wrapping.
- Context switcher is hidden on `< sm` — the nav drawer gets priority there.

## Accessibility

- Skip-to-content link is the first focusable element — jumps past the nav to
  `<main id="main">` (WCAG 2.4.1).
- Sidebar is wrapped in `<aside aria-label="Sidepanel">` and the nav in
  `<nav aria-label="Hovednavigation">`.
- Active nav item carries `aria-current="page"`.
- Drawer is `role="dialog" aria-modal`, closes on Escape, traps initial focus.
- All interactive chrome elements have a visible `focus-visible` ring (DRS
  green, 2px).
- Unread / escalation / approvals badges are announced as
  `"N ulæste notifikationer"` etc. via `aria-label`.
- Colour contrast: tested against WCAG AA with DRS green-dark (#2b6b32) on
  white (ratio 6.6:1) and drs-gray (#575756) on white (ratio 7.1:1).

## Toasts

Mount a single `<Toaster />` inside `AppShell` — every `toast(…)` call from
`sonner` anywhere in the tree lands there. Toasts auto-dismiss after 5 seconds
and carry a close button.

Common usage:

```ts
import { toast } from "sonner";
toast.success("Alarmen er lukket");
toast.error("Kunne ikke oprette sag");
toast.warning("Maskinen har været offline i 30 min.");
```

## Active context

The `useActiveContext` store keeps the currently selected store / region /
chain id. It persists to `localStorage` under the key `vp:active-context` so
the selection survives reloads. Clear it on logout via `reset()` — the
`UserMenu` does this automatically.

Hooks that need to scope a query by active context:

```ts
const storeId = useActiveContext((s) => s.activeStoreId);
const { data } = useAlarms(storeId);
```

## Known limitations

- `/auth-redirect` currently reads the currently-mounted `useMsal()` instance.
  When a staff login is initiated from the store-persona-mounted login page,
  the redirect leg lands in the store-persona `PublicClientApplication` —
  `handleRedirectPromise` returns `null` there. The `getMsalInstance("staff")`
  fallback probe needed to repair this is tracked on the COMP-002 backlog.
- The `escalations` and `approvals` badge counters wire to `0` for now; the
  backing queries are added in their respective task rows.
- The `(hq)` layout mounts the store persona by default — staff users who
  need the HQ surface rely on the root provider already being `store` and a
  future enhancement will switch persona based on `getAllAccounts()` per
  tenant at layout time.
