# KPI API (`/api/v1/kpi`)

Backs the dashboard surface — journeys **JRN-005** (Købmand own-store dashboard, SCR-040/041), **JRN-008** (Distriktchef region overview, SCR-070), and **JRN-009** (DRS cross-store comparison, SCR-071). The underlying data source is the `vp.KpiSnapshot` table which is populated nightly by `KpiAggregateJob` — reads on the API are always a simple `SELECT` against an index, no on-the-fly aggregation.

All endpoints require an authenticated caller. Role scoping is enforced inside the handler, not on the route, so you will get a `401 Unauthorized` on missing auth and `403 Forbidden` on wrong role, not both on the same line. Window validation (inverted ranges or spans larger than `Kpi:MaxWindowDays`) returns `400 Bad Request`.

## Caching

`GET /kpi/store/{id}` and `GET /kpi/region/{id}` are cached in Redis for `Kpi:CacheTtl` (default **10 minutes**). The key shape is:

* Store: `vp:{env}:kpi:store:{storeId}:{from:yyyyMMdd}:{to:yyyyMMdd}`
* Region: `vp:{env}:kpi:region:{regionId}:{from}:{to}:{userId}` — **per-user** because the accessible-store intersection depends on the caller's token

`GET /kpi/compare` is **not cached** — the input cardinality is unbounded per call and the underlying query is sub-10ms in staging for ≤10 stores.

A Redis outage transparently falls back to a direct DB query; the circuit-breaker in `RedisCacheService` prevents cascading failures.

## Role scoping matrix

| Role | `/store/{id}` | `/region/{id}` | `/compare` |
|------|---------------|----------------|------------|
| Flaskedreng / Souschef | ✅ their stores only | ❌ 403 | ✅ filtered silently |
| Købmand | ✅ their stores only | ❌ 403 | ✅ filtered silently |
| Distriktchef | ✅ their stores only | ✅ region ∩ token stores | ✅ filtered silently |
| Hovedkontor | ✅ their chain | ✅ full region | ✅ full set |
| DRS KS / DRS TSG | ✅ all | ✅ full region | ✅ full set |

"Filtered silently" means inaccessible store ids are dropped from the response; the call still returns `200 OK` with whatever the caller is allowed to see. This matches the mobile/web comparison UX which treats the picker as "compare what I can see".

## Endpoints

### `GET /api/v1/kpi/store/{storeId}`

Daily KPI series for a single store across an inclusive date window.

**Route**: `storeId` (GUID, required)
**Query**: `from` (YYYY-MM-DD, required) · `to` (YYYY-MM-DD, required)

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | `StoreKpisDto` — `{ storeId, storeName, from, to, totals, today, dailySeries }` |
| 400 Bad Request | Invalid window or invalid date format |
| 401 Unauthorized | Missing or invalid token |
| 403 Forbidden | Caller has no access to the store |

`dailySeries` is **zero-filled** across the window — days with no snapshot row appear with `KpiMetrics.Empty`, which keeps the chart drawing code trivial on the client.

### `GET /api/v1/kpi/region/{regionId}`

Region-level rollup with per-store breakdown.

**Route**: `regionId` (string, required — V1 uses a two-character postal-code prefix; becomes a `vp.Region` FK under COMP-008)
**Query**: `from` (YYYY-MM-DD, required) · `to` (YYYY-MM-DD, required)

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | `RegionOverviewDto` — `{ regionId, from, to, storeCount, totals, stores[] }` |
| 400 Bad Request | Invalid window, invalid date format, or blank `regionId` |
| 401 Unauthorized | Missing or invalid token |
| 403 Forbidden | Caller role is Flaskedreng / Souschef / Købmand |

Empty intersection (Distriktchef with no overlap with the region's stores) returns a zero-row response — **not** 403 — because the region may legitimately contain stores the caller is blind to.

### `GET /api/v1/kpi/compare`

Side-by-side comparison of up to 10 stores on a single day (uses the latest snapshot on or before `on`).

**Query**: `storeIds` (comma-separated GUIDs, 1-10 entries) · `on` (YYYY-MM-DD, required)

**Responses**

| Status | Description |
|--------|-------------|
| 200 OK | `StoreComparisonDto` — `{ on, stores[] }` |
| 400 Bad Request | Empty or >10 store ids, or invalid GUIDs |
| 401 Unauthorized | Missing or invalid token |

## Example

```http
GET /api/v1/kpi/store/8f14e45f-ceea-467a-9575-d099a869c80a?from=2026-04-01&to=2026-04-07
Authorization: Bearer ...

200 OK
{
  "storeId": "8f14e45f-ceea-467a-9575-d099a869c80a",
  "storeName": "Netto Amagerbro",
  "from": "2026-04-01",
  "to": "2026-04-07",
  "totals": { "visitsCompleted": 87, "depositRefundedOre": 145250, ... },
  "today": { "visitsCompleted": 12, ... },
  "dailySeries": [
    { "date": "2026-04-01", "metrics": { ... } },
    ...
  ]
}
```
