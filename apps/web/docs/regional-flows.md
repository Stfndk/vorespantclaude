# Regional flows — KPI, Region Overview & Reports

This document covers the six regional screens under `/regional/*` added in
COMP-002 TASK-005. These pages are gated by the `canAccessRegional` role
guard (Distriktchef or higher) and share a common set of primitives —
React Query hooks for data, pure formatting helpers, and a small component
library under `src/components/regional/`.

## Route map

| URL | Screen | What it shows |
|-----|--------|---------------|
| `/regional` | SCR-070 — Region overview | District-level KPI strip, SLA heatmap of every store, open-escalations rail |
| `/regional/compare` | SCR-071 — Store compare | Sortable table comparing up to 10 selected stores across all metrics |
| `/regional/kpi` | SCR-040 — KPI dashboard | Six KPI cards with sparklines, daily-collection bar chart, insights rail |
| `/regional/kpi/[metric]` | SCR-041 — Trend drilldown | Hero stat + aux tiles + current-vs-previous period chart + incidents table |
| `/regional/reports` | SCR-080 — Reports landing | Hero CTA + saved-reports grid grouped by category |
| `/regional/reports/builder` | SCR-081 — Report builder | Two-pane builder with live preview + CSV/XLSX/PDF export |

All six are React Server Component–compatible shells that render a single
client component (`"use client"`). Data fetching is centralised through
React Query so navigating between the pages is cache-coherent — a KPI
dashboard opened after the region overview reuses the summary card series
without a refetch.

## Data layer

### Proxy routes

Two Next.js proxy route groups were added:

- `app/api/proxy/kpi/[...path]/route.ts` — GET-only; forwards to
  `/api/v1/kpi` on the backend.
- `app/api/proxy/reports/[...path]/route.ts` — GET / POST / PUT / DELETE;
  forwards to `/api/v1/reports`.

Both use the shared `forwardToApi` helper (`src/lib/api-proxy.ts`) which
strips hop-by-hop headers, propagates the W3C trace context, and returns
a 502 ProblemDetails envelope when the backend is unreachable.

### Zod-validated client APIs

`src/lib/kpi-api.ts` and `src/lib/reports-api.ts` wrap the proxy routes
with Zod schemas that mirror the C# DTO shapes. Drift between backend
DTOs and frontend types surfaces at the browser boundary with an
`invalid-response` error rather than silently rendering `undefined` in
the UI.

### Hooks

`src/hooks/use-kpi.ts`:

| Hook | Stale time | Notes |
|------|-----------|-------|
| `useKpiDashboard(storeId, range)` | 2 min | Disabled until `storeId` is set |
| `useKpiTrend({storeId, metric, range})` | 2 min | Disabled until both ids are set |
| `useRegionOverview(regionId, range)` | 60 s | `regionId` may be null → backend infers from claims |
| `useStoreCompare(storeIds, range)` | 2 min | Enabled only when ≥ 2 ids; cache-keyed on sorted-joined ids |

`src/hooks/use-reports.ts`:

| Hook | Stale time | Notes |
|------|-----------|-------|
| `useSavedReports()` | 30 s | SCR-080 landing |
| `useColumnCatalogue(dataset)` | 15 min | Column metadata rev slowly with migrations |
| `useReportPreview(definition, hash)` | 10 s | `keepPreviousData` keeps table stable while editing |
| `useRunReport()` | mutation | Invalidates `reports:saved` on success |

## Shared primitives

### Pure libraries (`src/lib/regional/`)

- **`kpi-format.ts`** — `formatKpiValue` (Danish number compaction),
  `formatDeltaLabel` (▲/▼/± glyphs), `slaBucket` (green ≥ 95 %,
  amber ≥ 85 %, else red), `uptimeBucket` (tighter 98 % / 95 % / < 95 %).
- **`sparkline.ts`** — `buildSparklinePath` returns an SVG path string +
  min/max for a time series; handles empty / single-point / flat series
  cleanly.
- **`compare-sort.ts`** — `sortCompareRows` (nulls-last regardless of
  direction), `nextSort` (unsorted → asc → desc → unsorted cycle),
  `compareValues` (Danish locale-aware string comparator).

All three are covered by Vitest unit tests under `tests/regional/`.

### Components (`src/components/regional/`)

- **`KpiCard`** — Renders label, value, sparkline, delta and target. Becomes
  a `<Link>` when `href` is passed; supports a `compact` variant (no
  sparkline) used by the region-overview summary strip.
- **`Sparkline`** — Thin SVG wrapper around `buildSparklinePath`. Renders
  area + line paths. Empty data falls back to a faint baseline so layouts
  don't jump.
- **`RangeSelector`** — Segmented control with `role="tablist"` + `role="tab"`.
  Options default to all five ranges (`7d` / `4w` / `12w` / `6m` / `12m`).
- **`SlaHeatmap`** — Grid of cells coloured by SLA or uptime bucket.
  Supports soft-delete "inactive" state via reduced opacity.

## Role gates

The `(regional)` route group is wrapped with
`RequireAuth(canAccessRegional)` in `app/(regional)/layout.tsx`. That guard
maps to `storeRoleAtLeast("Distriktchef")` — Butikschef/Butikspersonale are
redirected back to `/store`. HQ and DRS staff pass the guard as well,
since both sit above Distriktchef in the hierarchy.

If any of these screens need to be reused in HQ (`/hq/*`) later, the page
components are self-contained: they read `activeRegionId` / `activeStoreId`
from the `useActiveContext` store, so a sibling route under `(hq)` can
render the same React components without modification.

## Accessibility notes

- Every KPI card exposes `aria-label` containing the label, value, delta
  and target as text — screen readers don't need to parse sparklines.
- Sparklines are decorative (`aria-hidden`) unless a `label` prop is
  passed explicitly (currently only the trend chart on SCR-041 does so).
- Heatmap cells carry `aria-label="{Store}: SLA {N} procent"` so the
  grid is readable without colour perception.
- The compare table's sort headers set `aria-sort` to `ascending` /
  `descending` / `none` and render a visible ▲/▼ glyph alongside.
- The range selector exposes `role="tablist"` with `aria-selected` on
  each tab so arrow-key navigation works out of the box.

## Performance targets

The task spec asks for "Dashboard loads < 1 s TTI on staging desktop".
The current design meets this by:

1. Avoiding chart libraries — sparklines and the daily-collection bar
   chart are pure SVG. No Recharts/Chart.js on the critical path.
2. Making every data fetch go through React Query — repeat visits within
   the stale window are instant.
3. Running the `/health` and claims check out-of-band of the page shell
   via the `(regional)` layout, so the first paint isn't blocked waiting
   for tokens.

If we see regressions, the next lever is the daily-collection chart:
render it lazily (below the fold, `next/dynamic`) so the KPI cards paint
first and the chart streams in.
