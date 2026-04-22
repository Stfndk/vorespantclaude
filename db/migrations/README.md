# Vores Pant — database migrations

SQL migration scripts that DbUp applies to `sqldb-vorespant-{env}` on every
service rollout. Authored here, executed by
[`db/runner/`](../runner/Program.cs) inside the
`vorespant-migrate-{env}-we` Azure Container Apps Job.

> **Invariant**: the schema and the API image always move together. A new
> API image is never rolled out until its matching migration job exits `0`.
> If you are adding a script, expect the deploy workflow to run it against
> staging on PR merge, and against production after the manual approval
> gate.

---

## Script authoring rules

1. **Naming**: `V{NNNN}__{snake_case_description}.sql` — four-digit
   zero-padded prefix, two underscores, lower-case description.
   DbUp orders scripts alphabetically, and the double underscore is the
   delimiter in the journal display. Examples:
   - `V0001__initial_schema.sql`
   - `V0002__seed_reference_data.sql`
   - `V0017__add_visit_proof_url.sql`
2. **Never renumber or rename a deployed script.** DbUp stores the
   filename in `vp.SchemaVersions`; changing it creates a duplicate apply
   and will crash the runner in any environment that already saw the
   original name.
3. **One migration per logical change.** Prefer several focused scripts
   over one mega-script — rollbacks, reviews and journal diagnostics all
   get easier.
4. **Every script must be idempotent in spirit** — DbUp won't run it twice
   against the same database, but a failed partial run must be safe to
   retry. Wrap DDL that could leave objects half-created in
   `IF NOT EXISTS` / `DROP IF EXISTS` where T-SQL supports it.
5. **Transactions**: the runner uses `.WithTransactionPerScript()`.
   Anything non-transactional (e.g. `CREATE INDEX ... ONLINE = ON`,
   backfills of multi-GB tables) must live in its own migration and is
   explicitly called out in the PR description.
6. **Schema**: everything lives under `vp.*`. No objects in `dbo` — the
   schema separation gives us a clean boundary for permission grants and
   journal hygiene.
7. **Standard audit columns** on every business table:
   - `Id UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID()` — PK, non-clustered
   - `ClusterKey BIGINT IDENTITY(1,1) NOT NULL` — clustered key, insert-ordered to avoid GUID page splits
   - `CreatedAt DATETIMEOFFSET(3) NOT NULL DEFAULT SYSUTCDATETIME()`
   - `UpdatedAt DATETIMEOFFSET(3) NOT NULL DEFAULT SYSUTCDATETIME()` — bumped by the AFTER UPDATE trigger from `V0001`
   - `DeletedAt DATETIMEOFFSET(3) NULL` — soft delete; filter out in every read path
   - `RowVersion ROWVERSION NOT NULL` — optimistic concurrency
8. **Unique indexes on soft-deleted tables must be filtered**:
   `... WHERE DeletedAt IS NULL`. Otherwise re-creating a row with the
   same natural key after a soft delete will fail.
9. **New tables** require:
   - the trigger added to the `V0001` trigger generator cursor, OR
   - an explicit `CREATE TRIGGER TR_{Table}_UpdatedAt` in the migration
     that adds the table.
10. **No DML against tables owned by another component** without a paired
    ADR. If your change backfills data that a running service reads, the
    API rollout must either tolerate both the old and new shape or be
    gated separately.
11. **Set-based only.** Cursors are acceptable in the migration DDL (we
    use one in `V0001` to generate triggers) but never for data
    manipulation — rewrite as `UPDATE … FROM` / `MERGE`.

---

## Local development loop

The runner builds and runs against any SQL Server reachable from your
machine, including the local stack in `docker-compose.yml`.

```bash
# 1. Start the local SQL Server container (uses SA auth — dev only)
docker compose up -d sql

# 2. Run migrations from the repo root
cd db/runner
export SQL_CONNECTION='Server=localhost,1433;Database=vorespant;User ID=sa;Password=Your_password123;Encrypt=False;TrustServerCertificate=True;'
dotnet run --project Vorespant.Db.Runner.csproj
```

The local connection string uses SQL auth because containers don't carry
an AAD identity. The `Program.cs` code path still tries to fetch a token,
but the `AccessToken` assignment is skipped when the connection string
carries `User ID=` (it short-circuits via `SqlConnection`'s native auth).
Against Azure SQL — both in CI and in any env — the runner uses AAD only.

### Running against Azure SQL from your laptop

```bash
az login
# The Entra group `drs-vorespant-{env}-sql-admin` must contain your user.
export SQL_CONNECTION='Server=sql-vorespant-dev-we.database.windows.net;Database=sqldb-vorespant-dev;Encrypt=Strict;'
dotnet run --project Vorespant.Db.Runner.csproj
```

`DefaultAzureCredential` falls through to `AzureCliCredential` when no MI
is present. No password, no SQL login.

### Dry-run a new script

DbUp doesn't ship a dry-run mode, but you can preview ordering and
journal state with:

```bash
dotnet run --project Vorespant.Db.Runner.csproj -- --list
```

> The `--list` flag is read from `Environment.GetCommandLineArgs()` —
> see `Program.cs`. When present, the runner connects, prints the
> `vp.SchemaVersions` contents and the pending scripts, and exits `0`
> without applying anything.

---

## Deploy pipeline integration

`.github/workflows/deploy.yml` orchestrates the rollout in three steps:

1. **Build & push the migrate image** to
   `crvorespantshared.azurecr.io/vorespant-migrate:{sha}`.
2. **Start the job**:
   ```bash
   az containerapp job start \
     --name vorespant-migrate-${ENV}-we \
     --resource-group rg-vorespant-${ENV} \
     --image crvorespantshared.azurecr.io/vorespant-migrate:${SHA}
   ```
   The workflow then polls `az containerapp job execution list --show-latest`
   until the execution reports `Succeeded` or `Failed`, with a 15-minute
   ceiling (replicaTimeout is 900s plus overhead).
3. **Roll the API** to the same SHA, only if the job succeeded.

If the job fails the workflow aborts; the API stays on the previous
image and the new SHA is never deployed. Recovery options (in order of
preference):

1. Fix-forward — add a new migration that corrects the half-applied
   state, push a new SHA, re-run the pipeline. DbUp will skip
   already-applied scripts by name.
2. If `vp.SchemaVersions` is wedged because a script partially ran
   outside a transaction, an operator deletes the offending row under
   change control and the fix-forward migration handles the rest.
3. Full restore from LTR is the last resort — see
   [`operations/runbooks/restore-database.md`](../../architecture/operations/runbooks/restore-database.md).

---

## Authoring checklist (paste into your PR)

- [ ] File is named `V{NNNN}__{snake_case}.sql`, next number in sequence
- [ ] Objects live under `vp.*`
- [ ] Standard audit columns present on new business tables
- [ ] Unique indexes on soft-delete tables are filtered
- [ ] `UpdatedAt` trigger added (either extends `V0001` generator or
      explicit `CREATE TRIGGER`)
- [ ] MERGE / INSERT statements are idempotent
- [ ] No DML against another component's tables (or paired ADR attached)
- [ ] Tested locally against the `sql` compose service and at least one
      `dotnet run` end-to-end

---

## Related

- Runner source: [`db/runner/Program.cs`](../runner/Program.cs)
- Job infrastructure: [`infra/modules/aca-job-migrate.bicep`](../../infra/modules/aca-job-migrate.bicep)
- SQL server + database: [`infra/modules/sql.bicep`](../../infra/modules/sql.bicep)
- Deploy workflow: [`.github/workflows/deploy.yml`](../../.github/workflows/deploy.yml)
- Database docs: [`docs/database/index.md`](../../docs/database/index.md)
