# API Management — library documentation

This document is the operator-facing guide to the Vores Pant APIM estate. It
is the first thing an on-call engineer reads when the gateway is misbehaving
and the first thing a new developer reads before touching a policy.

It is intentionally tight — everything here should fit on a laptop screen
without scrolling, and every bullet should tie back to a file or a runbook
rather than an explanation. If something deserves a deep dive, it is linked
out from here, not inlined.

---

## One-line mental model

Front Door terminates TLS and enforces the WAF → Private-Link to **APIM** →
APIM validates the JWT, rate-limits per user, and forwards to the backend
Container App over its private internal FQDN.

If you need to know anything beyond that to reason about a request, the
architecture has drifted; raise an incident.

---

## Instances

| Env      | Name                        | SKU           | RG                        | Public access |
|----------|-----------------------------|---------------|---------------------------|---------------|
| dev      | apim-vorespant-dev-we       | Standard v2   | rg-vorespant-dev          | Disabled      |
| staging  | apim-vorespant-staging-we   | Standard v2   | rg-vorespant-staging      | Disabled      |
| prod     | apim-vorespant-prod-we      | Premium v2    | rg-vorespant-prod         | Disabled      |

Only AFD can reach APIM — the approved Private Link is the single ingress
path. The `.azure-api.net` hostname resolves, but any call without the AFD
Private Link header is refused at the gateway.

---

## Products

| Product              | Subscription key | JWT required | Rate limit (per sub/IP) | Consumers                    |
|----------------------|------------------|--------------|-------------------------|------------------------------|
| vorespant-public     | No               | Yes          | 300 / 60 s per IP       | Mobile app + web SPA         |
| vorespant-partner    | Yes              | Yes (partner role) | 600 / 60 s per sub | Tomra telemetry, DR settlement |

The public product is the default for end-user traffic. The partner product
gates machine-to-machine calls behind a second factor (subscription key)
*and* a JWT role check — see `apim/policies/product-partner.xml`.

---

## JWT validation

Both issuers are validated by a single `validate-jwt` policy in
`apim/policies/global.xml`:

- **Customer tokens** — issued by Entra External ID (`vorespant.ciamlogin.com`),
  audience `api://vorespant`, carry `store_ids` / `chain_id` / `role` claims.
- **Staff tokens** — issued by the DRS workforce tenant
  (`dansk-retursystem.dk`), audience `api://vorespant-staff`, carry `roles`
  (KS / TSG / Finance / IT) mapped from Entra groups.

APIM picks the right issuer automatically from the `iss` claim. Clock skew
is 30 seconds. Every request that reaches the backend has already passed
this check — the backend does not re-validate the signature.

---

## Named values

Sourced from Azure Key Vault via the APIM instance's Managed Identity.
No secrets are inlined in policy XML.

| Name                             | Type    | Source      |
|----------------------------------|---------|-------------|
| issuer-externalid                | URL     | Literal     |
| issuer-workforce                 | URL     | Literal     |
| backend-api-fqdn                 | string  | Literal     |
| appinsights-instrumentation-key  | secret  | Key Vault   |

To rotate the App Insights key, write the new value to the shared KV secret —
APIM picks it up within 4 hours. For immediate rotation, purge the named
value cache via `az apim nv update --refresh-secret`.

---

## Rate limiting

Two layers apply to every request:

1. **Per-user** (`rate-limit-by-key`, 120/min) — keyed on the `oid` claim
   from the JWT. Enforced at the API scope in `global.xml`. A hot user
   breaching this is pager-worthy — it usually means a client bug.
2. **Per-product** — 300/min per IP on `vorespant-public`, 600/min per
   subscription on `vorespant-partner`. Absorbs abusive peers without
   punishing the rest of the user base.

AFD's WAF adds a third layer above APIM (6 000 / 5 min per IP globally,
600 / 5 min on `/api/v1/auth/*`). Run out of capacity there first; APIM
should only ever see smooth traffic.

---

## Correlation IDs

Every request is stamped with an `x-correlation-id` — either the caller's
value if they sent one, or a fresh GUID. The ID is propagated to the backend
in the `x-correlation-id` header, returned to the caller in the response,
and recorded in App Insights + Log Analytics. When triaging, grep for the
ID across:

- AFD — `AzureDiagnostics | where Category == "FrontDoorAccessLog"`
- APIM — `ApiManagementGatewayLogs`
- Backend — `AppRequests` + structured logs in `AppTraces`

---

## APIOps workflow

All APIM state lives in Git under `apim/`:

```
apim/
├── policies/
│   ├── global.xml              ← API-scope policy (JWT, rate limit, headers)
│   ├── product-public.xml      ← public product policy
│   └── product-partner.xml     ← partner product policy
└── openapi/
    └── vorespant-v1.json       ← OpenAPI 3.0 spec, version 1
```

The APIOps publisher image (`ghcr.io/azure/apiops/publisher`) is the only
thing that writes to APIM. It runs in `.github/workflows/apim-deploy.yml`:

1. PRs validate XML + OpenAPI + Spectral, then run the publisher in
   dry-run mode against dev and post the diff as a PR comment.
2. Merges to main publish to **dev** then **staging** in sequence.
3. GitHub releases tagged `v*` publish to **prod** after manual approval.

Nothing else — no portal edits, no `az apim` commands in runbooks, no
Terraform — writes to APIM. If portal drift is detected, the next APIOps
run reverts it; that's intentional.

---

## Operational diagnostics

- `applicationinsights` logger is wired to every API with 100 % sampling
  in non-prod and 50 % in prod. Correlation ID is captured as both
  request + response headers.
- `GatewayLogs` and `WebSocketConnectionLogs` flow into the shared LAW.
- Alerts (defined in `infra/modules/apim-alerts.bicep`, wired per env):
  - 5xx rate > 1 % over 10 min → P2
  - p95 gateway latency > 1 s over 10 min → P2
  - JWT validation failure rate > 20 req/s for 5 min → P2 (possible attack)
  - Backend unreachable (`BackendConnectionFailure`) > 10 / min → P1

---

## Runbooks

Nothing lives only in this doc — when a thing needs doing, the authoritative
text is under `docs/operations/runbooks/`.

- `apim-deploy-rollback.md` — revert an APIOps publish that broke prod
- `apim-secret-rotation.md` — swap out a named value without downtime
- `apim-certificate-refresh.md` — rotate the custom-domain TLS cert
- `apim-replay-attack-response.md` — what to do when the JWT failure alert fires
- `apim-backend-unreachable.md` — triage the backend connectivity alert

---

## Gotchas

1. **Premium v2 vs Standard v2** — `subnetId` is only honoured on the
   Premium SKU. Non-prod stays on Standard v2 to save ~5 k DKK / month;
   public access is still `Disabled` because AFD Private Link works on
   both SKUs.
2. **Policy XML is CDATA-sensitive** — the outbound `<value>@(...)</value>`
   is a policy expression, not a literal. Changing `@((string)...)` to
   `@(string)` will silently null out the header at runtime. Lint the
   policy with `xmllint --noout` in CI, but do not rely on that catching
   logical errors — read every policy change on its own.
3. **`rate-limit-by-key` fallback** — the `counter-key` expression falls
   back to `context.Request.IpAddress` when the JWT claim is missing. This
   is deliberate for unauthenticated paths under `vorespant-public`, but
   means a NAT'd mobile fleet can share a bucket. Revisit if we see
   legitimate 429s from a single IP.
4. **APIOps is eventually consistent** — after a publish, `az apim show`
   reflects the new state within a few seconds, but the gateway cache can
   take up to 2 minutes to pick up a policy change. Don't run smoke tests
   faster than that.
