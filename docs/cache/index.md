# Vores Pant — Redis Cache

Azure Cache for Redis is the single shared key-value store across API and DIS
Adapter. It backs master-data lookups (store metadata, deposit tariff, holiday
calendar), KPI response caches, rate-limit counters, and idempotency keys.

Redis is strictly **cache-aside**: every cache miss — or Redis outage — falls
through to Azure SQL. No data lives only in Redis. That means we can evict
anything on memory pressure (`allkeys-lru`) and tolerate a full Redis failure
without taking the API down.

---

## Tiers and sizing

| Environment | Tier       | Family | Capacity | Replicated | Memory |
|-------------|------------|--------|----------|------------|--------|
| dev         | Basic      | C      | 0        | No         | 250 MB |
| staging     | Basic      | C      | 0        | No         | 250 MB |
| prod        | Standard   | C      | 1        | Yes        | 1 GB   |

**Why Standard C1 in prod, not Premium.** Premium is the right answer the day
we need data-persistence (RDB/AOF snapshots), clustering, or VNet-injection
(subnet-joined Redis rather than PE). None of those apply today. Cache-aside
means persistence would just delay startup after an outage — the API repopulates
naturally from Azure SQL.

**Why Basic in non-prod.** No SLA on Basic (single-node, no replica), but
non-prod cost beats availability. `maxmemory-policy allkeys-lru` is identical
in both tiers so behaviour under pressure is identical.

SKU changes require destroy + recreate in Azure. The intent is to land on the
right SKU once per environment — we do not dial up during an incident.

---

## Security posture

| Setting                    | Value       | Why                                              |
|----------------------------|-------------|--------------------------------------------------|
| `enableNonSslPort`         | false       | TLS-only wire; port 6379 never accepts a client  |
| `minimumTlsVersion`        | 1.2         | TLS 1.0/1.1 are deprecated                       |
| `publicNetworkAccess`      | Disabled    | Only reachable via private endpoint              |
| `redisConfiguration.aad-enabled` | true (prod) | Entra auth — MI on the consumer app     |
| `maxmemory-policy`         | allkeys-lru | Evict any key under pressure — safe for cache-aside |

**Access keys remain provisioned** on Basic (the tier does not support
`aad-enabled`). The application never uses them — StackExchange.Redis connects
with `DefaultAzureCredential`. Access keys are rotated quarterly via
`infra/scripts/rotate-redis-keys.sh` and stored in Key Vault as
`Redis-PrimaryKey` / `Redis-SecondaryKey` for the rare local-dev case where a
developer needs direct access.

---

## Connecting from a service

Services inject `ICacheService` (from `Vorespant.Cache`) and never talk to
Redis directly. The factory resolves an Entra token for
`https://*.cacheinfra.windows.net/:8080/.default` via `DefaultAzureCredential`
and passes it to `ConnectionMultiplexer.Connect(...)`.

```csharp
public sealed class DepositTariffService(ICacheService cache, IDepositRepository db)
{
    public Task<DepositTariff> GetAsync(string code, CancellationToken ct) =>
        cache.GetOrSetAsync(
            key:     $"vp:prod:global:deposit:{code}",
            ttl:     TimeSpan.FromMinutes(15),
            factory: () => db.GetByCodeAsync(code, ct),
            ct:      ct);
}
```

---

## Keyspace conventions

Every key follows `vp:{env}:{scope}:{entity}:{id}` — the `env` prefix prevents
cross-environment collisions when we share tooling, and the `scope` distinguishes
tenant/chain-scoped keys from globals.

| Pattern                                   | Example                                   | TTL   |
|-------------------------------------------|-------------------------------------------|-------|
| `vp:{env}:global:deposit:{code}`          | `vp:prod:global:deposit:A`                | 15 m  |
| `vp:{env}:global:holiday:{YYYY-MM-DD}`    | `vp:prod:global:holiday:2026-06-05`       | 24 h  |
| `vp:{env}:store:{storeId}:today`          | `vp:prod:store:...:today`                 | 1 m   |
| `vp:{env}:user:{userId}:rate:{endpoint}`  | `vp:prod:user:...:rate:POST:/api/v1/...`  | 60 s  |
| `vp:{env}:idem:{requestId}`               | `vp:prod:idem:7f3e-...`                   | 24 h  |

**Never put PII in a key or a value.** GDPR simplifier: if a regulator ever
asks us to prove Redis contents, the answer is always "derived from SQL, no
PII beyond opaque user ids". Keys are opaque ids; values are JSON payloads
with an allow-list of non-personal fields.

---

## Failure modes

Redis going down does **not** take the API down. `ICacheService` has a Polly
circuit breaker in front of every call; when it trips, the service falls back
to the source-of-truth (Azure SQL). `/health/ready` exposes the state:

- Redis healthy → 200 OK
- Redis unreachable for > 5 s → 503 (pod drained, ACA revision cycles)
- Redis auth failing (e.g. expired token, wrong MI) → 503 + high-severity log

Cache hit-ratio is on the main Ops Workbook (COMP-016 TASK-002). A sustained
hit-ratio below 60 % for 15 minutes pages the on-call — it usually means a
deploy shipped a mis-namespaced key or a TTL that's too short.

---

## Provisioning workflow

1. `infra/modules/redis.bicep` provisions one cache per env, disables public
   access, and attaches diag settings to the env LAW.
2. `infra/environments/{env}/main.bicep` invokes the module and wires outputs.
3. Once COMP-005 lands the VNet + `privatelink.redis.cache.windows.net` zone,
   update the env `main.bicep` to pass `subnetId` + `privateDnsZoneId` — the
   module composes the private endpoint automatically.
4. The seed-keyvault script stores `ConnectionString-Redis` so services pick
   it up from KV via ACA secret refs rather than hard-coded hostnames.
5. Each consumer Container App's user-assigned MI needs the
   **Redis Cache Contributor** role on the Redis instance — granted via
   `role-assignment.bicep` alongside the ACA module (COMP-005 TASK-004).

---

## Related ADRs

- `docs/adr/ADR-005-redis-standard-c1.md` — Why Standard C1 over Premium
- `docs/adr/ADR-006-cache-aside-everywhere.md` — Why we never write-through
