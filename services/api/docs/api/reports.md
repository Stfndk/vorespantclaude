# Reports API (`/api/v1/reports`)

One-shot KPI report downloads in CSV, XLSX, or PDF. Backs screens **SCR-080** (Distriktchef monthly report) and **SCR-081** (DRS ad-hoc export).

The underlying data is the same as `/api/v1/kpi` — the `vp.KpiSnapshot` table populated nightly. A report is a flattened projection: one row per (store × day) across the window the caller asks for.

## Format choices

| Format | Content-Type | Use-case | Implementation |
|--------|-------------|----------|----------------|
| `csv` | `text/csv; charset=utf-8` | Pivot tables, data science, Excel on Danish locale | RFC-4180 quoting, UTF-8 BOM |
| `xlsx` | `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` | Exec-facing, styled, includes date formatting | ClosedXML, DRS green header, frozen first row |
| `pdf` | `application/pdf` | Emailable archival, legal audit trail | QuestPDF, A4 landscape, page numbers |

All three formats share the **same 15-column layout** so QA can cross-check numbers: `Date, Store ID, Store, Visits completed, Visits auto-approved, Visits escalated, Visits cancelled, RVM alarms opened, RVM resets succeeded, RVM resets failed, Service cases opened, Service cases resolved, Deposit receipts, Deposit refunded (DKK), Active staff`.

Deposit amounts are stored in øre and converted to kroner (÷100) at render time.

## Row cap

Reports are capped at `Kpi:MaxReportRows` (default **1550** = 50 stores × 31 days). Requests that estimate above the cap return `400 Bad Request` with a message instructing the caller to narrow either the window or the store list. Anything larger must go through the async job queue (future work; currently out of scope).

## PDF concurrency cap

PDF rendering is CPU- and memory-heavy. `KpiReportRenderer` owns a process-wide `SemaphoreSlim` sized to `Kpi:MaxConcurrentPdf` (default **2**); requests beyond that wait for a slot instead of starting a parallel render. Callers see tail latency, not failure.

## No cache

Reports are not cached — the input cardinality is too variable, the cache hit rate would be near zero, and the underlying rows are already small. Every call is a direct DB read + render.

## Role scoping

| Role | Passing `storeIds: []` | Passing `storeIds: [A, B]` |
|------|------------------------|-----------------------------|
| Flaskedreng / Souschef / Købmand | all of caller's stores | filtered to caller's stores |
| Distriktchef | all of caller's stores | filtered to caller's stores |
| Hovedkontor | all of caller's chain (= all requested) | all requested |
| DRS KS / DRS TSG | all of caller's chain (= all requested) | all requested |

An empty accessible set returns an **empty file** (not 403) — the UI always has a valid link to render.

## Endpoint

### `POST /api/v1/reports`

**Request body**

```json
{
  "storeIds": ["8f14e45f-ceea-467a-9575-d099a869c80a", "..."] /* or null/[] for "all accessible" */,
  "from": "2026-04-01",
  "to": "2026-04-30",
  "format": "xlsx",          /* "csv" | "xlsx" | "pdf" */
  "title": "April monthly"   /* optional, used in PDF header only */
}
```

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | Binary body with `Content-Disposition: attachment; filename="vorespant-kpi-20260401-20260430.xlsx"` |
| 400 Bad Request | Unknown format, invalid window, estimated row count over the cap |
| 401 Unauthorized | Missing or invalid token |

## Example

```bash
curl -X POST https://api.vorespant.dk/api/v1/reports \
     -H "Authorization: Bearer $TOKEN" \
     -H "Content-Type: application/json" \
     -d '{ "storeIds": [], "from": "2026-04-01", "to": "2026-04-07", "format": "csv" }' \
     -o april-week.csv
```
