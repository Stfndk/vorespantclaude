# Vorespant.Data — data-access library

Shared .NET library (`services/shared/Vorespant.Data`) used by every service
that talks to `sqldb-vorespant-{env}`. Wraps Dapper + Microsoft.Data.SqlClient
+ Polly with the project-standard conventions: AAD-only auth, Encrypt=Strict,
parameterised SQL, soft-delete filters, and a shared transient-error retry
pipeline.

---

## Registering the library

From any `IServiceCollection` (API, worker, or job):

```csharp
using Vorespant.Data.DependencyInjection;

builder.Services.AddVorespantData(builder.Configuration, options =>
{
    options.ApplicationName = "vorespant-api"; // the service short-name
});
```

Defaults that land without a callback:

| Option | Default | Notes |
|---|---|---|
| `ConnectionStringKey` | `SQL_CONNECTION` | Matches the ACA Key Vault secret-ref wiring |
| `ApplicationName` | `vorespant-service` | Override per service so SQL DMVs disambiguate |
| `TokenScope` | `https://database.windows.net/.default` | Should never change |
| `ConnectTimeoutSeconds` | `30` | Accounts for cold-start PE DNS warm-up |

---

## Connection strategy

`SqlConnectionFactory.CreateAsync` is the only code path that constructs a
`SqlConnection` in the entire stack. On every call it:

1. Reads the connection string from `SQL_CONNECTION` (or falls back to
   `ConnectionStrings:Default`) and rewrites it via
   `SqlConnectionStringBuilder`:
   - `Encrypt = Strict`
   - `TrustServerCertificate = false`
   - `MultipleActiveResultSets = false` (MARS off — use explicit transactions)
   - `ApplicationName = {service short-name}`
   - `ConnectTimeout = 30`
2. Detects whether the string carries SQL-auth credentials. **Azure SQL is
   AAD-only**, so in every deployed environment the check falls through to
   AAD mode. Only local `docker compose` (SQL server with SA auth) uses SQL
   auth.
3. In AAD mode, acquires an access token from `DefaultAzureCredential`
   (interactive / VS / VSCode branches disabled) against
   `https://database.windows.net/.default`. Tokens are cached for their
   lifetime with a two-minute refresh skew and a per-process semaphore
   guarding refresh.
4. Attaches the token via `SqlConnection.AccessToken` and calls `OpenAsync`.

> **Local developer loop**: run against the `sql` service in
> `docker-compose.yml` with a connection string that carries
> `User ID=sa;Password=…`. The factory sees the credentials and skips the
> token attach automatically. No feature flags needed.

---

## Running queries

Repositories should call the shared `DapperExtensions` helpers, never raw
Dapper. The helpers run inside `SqlRetry.Pipeline`, which retries on the
Azure SQL transient-error list (40501, 40613, 49918-20, 10928-9, etc.)
with exponential backoff + jitter, capped at three attempts.

```csharp
public async Task<Store?> GetByIdAsync(Guid id, CancellationToken ct)
{
    const string sql = @"
        SELECT Id, ExternalStoreCode, DisplayName, ...
        FROM vp.Store
        WHERE Id = @Id AND DeletedAt IS NULL;";

    using var conn = await _connections.CreateAsync(ct);
    return await conn.QuerySingleOrDefaultAsync<Store>(sql, new { Id = id }, ct: ct);
}
```

Rules, in order of importance:

- **Parameterise every SQL value.** No string interpolation, no `$"… {id} …"`.
  Dapper parameters are the only accepted path; a PR that smells of
  interpolated SQL will be sent back on review.
- **Filter on `DeletedAt IS NULL` unless you specifically need soft-deleted
  rows** (audit queries, compliance reporting). Reads of live data must
  always apply the filter. The repos in this library do; downstream code
  should too if it touches `vp.*` directly.
- **Use `DapperExtensions` helpers, not raw Dapper.** If a call path really
  must opt out of retries (rare — usually because the statement is
  non-idempotent and not inside a transaction), use `RawExecuteAsync` /
  `RawQueryAsync` and justify it with an inline comment.
- **Optimistic concurrency via `RowVersion`.** Updates include
  `AND RowVersion = @RowVersion` in the WHERE clause; callers check the
  affected-row count (`== 1` means success, `== 0` means the row moved
  under us) and translate to a domain-level "concurrency conflict" error.
- **Soft-delete is `SET DeletedAt = SYSUTCDATETIME()`**, not `DELETE`.
  The filtered unique indexes in V0001 allow natural keys to be reused
  after a soft delete — if you hard-delete you break that property.

---

## Transactions

For multi-statement writes, open a `SqlTransaction` from the connection
returned by the factory and pass it into each `DapperExtensions` call:

```csharp
using var conn = (SqlConnection)await _connections.CreateAsync(ct);
using var tx = conn.BeginTransaction();

try
{
    await conn.ExecuteAsync(insertVisitSql, visit, transaction: tx, ct: ct);
    await conn.ExecuteAsync(updateStoreSql, store,  transaction: tx, ct: ct);
    tx.Commit();
}
catch
{
    tx.Rollback();
    throw;
}
```

Two guardrails:

1. The retry pipeline is safe to keep enabled inside a transaction — SQL's
   transient errors are thrown before the transaction is committed, so a
   retry restarts with the same pre-transaction state. However, if a
   transient error surfaces *after* `Commit()` has been sent but before the
   client sees the ack, the retry will re-execute — make commands
   idempotent or use `RawExecuteAsync` for the commit-side call.
2. Don't mix ambient `TransactionScope` and explicit `SqlTransaction` on
   the same connection. Pick one; the team convention is explicit
   `SqlTransaction` so MARS is unnecessary and the connection string stays
   minimal.

---

## Observability

Microsoft.Data.SqlClient emits `System.Data.SqlClient` activity sources that
the Vorespant.Observability library binds into Azure Monitor as
`Dependency` telemetry. Each query surfaces as a dependency span with:

- `DependencyType`: SQL
- `Name`: the database name
- `Data`: `CommandText` is **off** by default (PII) — override via
  `AzureMonitorExporter` options if diagnosing a hot query path.
- `Duration`, `Success`, `ResultCode` (SQL error number or `0`).

Add an override only in a short-lived diagnostic deploy and revert immediately.

---

## Adding a new repository

1. Add the entity POCO under `Entities/` deriving from `DataEntity`.
2. Add the repository under `Repositories/` implementing `IRepository<T>`
   plus any domain-meaningful query methods.
3. Register the repository in `ServiceCollectionExtensions.AddVorespantData`
   with both the concrete type and the `IRepository<T>` generic binding.
4. Add integration tests under
   `services/shared/Vorespant.Data.IntegrationTests/` that exercise
   create → read → update → soft-delete on a live Azure SQL database
   (Respawn resets state between tests — see
   [`testing.md`](../../requirements-workspace/implementation/standards/coding-conventions.md)).
5. Update this doc's **Adding a new repository** section with anything the
   next person might trip over.

---

## Related

- Schema: [`vorespant/db/migrations/V0001__initial_schema.sql`](../../db/migrations/V0001__initial_schema.sql)
- Migration runner: [`vorespant/db/runner/Program.cs`](../../db/runner/Program.cs)
- Database overview: [`index.md`](./index.md)
