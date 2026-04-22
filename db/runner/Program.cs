using Azure.Core;
using Azure.Identity;
using DbUp;
using DbUp.Engine;
using DbUp.Engine.Output;
using DbUp.Engine.Transactions;
using DbUp.Support;
using Microsoft.Data.SqlClient;
using Serilog;
using Serilog.Formatting.Compact;

// =============================================================================
//  Vores Pant — DbUp migration runner (COMP-009 / TASK-002)
// -----------------------------------------------------------------------------
//  Runs as an Azure Container Apps Job: vorespant-migrate-{env}-we. One-shot,
//  exits 0 on success / non-zero on failure. The deploy.yml workflow starts
//  this job before rolling the API image so every service update lands on a
//  schema that already has the migrations applied.
//
//  Connection strategy:
//    SQL_CONNECTION env var holds an ADO.NET connection string targeting the
//    logical server FQDN (sql-vorespant-{env}-we.database.windows.net).
//
//    Two authentication modes are supported, picked by what the connection
//    string already carries:
//
//      1. The string contains `Authentication=...` (e.g. "Active Directory
//         Default", "Active Directory Managed Identity"). SqlClient drives
//         its own token acquisition — the runner does nothing extra. This is
//         the preferred form for local dev (`dotnet run` with
//         `Authentication="Active Directory Default"` picks up your
//         `az login` context through the DefaultAzureCredential chain) and
//         also the form the dev launchSettings.json ships with.
//
//      2. The string has no `Authentication=...` and no `User ID=` + password
//         — legacy AAD path. The runner fetches a token via
//         DefaultAzureCredential (the ACA Job's user-assigned MI in prod, the
//         az-login context locally) and attaches it via SqlConnection
//         .AccessToken. This is how the ACA Job spec currently ships.
//
//    A SQL login (User ID + Password) is tolerated for local SQL Server
//    containers — in that case no token is attached and SqlClient handles
//    auth natively.
//
//  SqlClient throws InvalidOperationException if both `Authentication=...`
//  and `AccessToken` are set, which is why mode 1 MUST skip the explicit
//  token attach.
//
//  Encrypt is floor-clamped to Mandatory (so Optional can't slip through)
//  but the caller's Encrypt=Strict or Encrypt=True (Mandatory) is preserved.
//  TrustServerCertificate defaults to false — only respected when the caller
//  explicitly opts in (local SQL Server containers with a self-signed cert).
//  The ACA Job spec never sets it, so production posture is unchanged.
//
//  Scripts are discovered on disk at ./migrations/*.sql (copied into the
//  image by the Dockerfile). Naming convention: Vxxxx__description.sql.
//  Ordering is alphabetical, which matches numeric prefixes.
// =============================================================================

const string AccessTokenScope = "https://database.windows.net/.default";
const string MigrationsDirName = "migrations";
const string MigrationsDirEnvVar = "SQL_MIGRATIONS_DIR";

// Journal location. DbUp writes a row per applied script to
// [vp].[SchemaVersions]; the schema must exist before DbUp tries to create
// that table, which is why the runner pre-creates the schema in a small
// bootstrap step (see EnsureJournalSchemaAsync). V0001 creates `vp` as well
// via `IF NOT EXISTS`, so double-creation is safe.
const string JournalSchemaName = "vp";
const string JournalTableName = "SchemaVersions";

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new CompactJsonFormatter())
    .CreateLogger();

try
{
    var connectionString = Environment.GetEnvironmentVariable("SQL_CONNECTION");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        Log.Fatal("SQL_CONNECTION environment variable is not set");
        return 2;
    }

    // Fix up the connection string to enforce our non-negotiable safety floor.
    // Encrypt is clamped to at least Mandatory (Optional is rejected outright)
    // but Strict is preserved — we never silently downgrade whatever the caller
    // passed. TrustServerCertificate defaults to false and is only respected
    // when the caller explicitly opts in — typical only for local SQL Server
    // containers with a self-signed cert. The ACA Job spec never sets it, so
    // production behaviour is unchanged.
    var csb = new SqlConnectionStringBuilder(connectionString)
    {
        // Never enable MARS on the migration runner — DbUp is single-threaded.
        MultipleActiveResultSets = false,
        ConnectTimeout = 30,
        ApplicationName = "vorespant-migrate"
    };

    if (csb.Encrypt == SqlConnectionEncryptOption.Optional)
    {
        // The caller asked for unencrypted — upgrade to Mandatory. Azure SQL
        // would reject Optional anyway, but enforcing here makes the posture
        // explicit for on-prem SQL Server too.
        csb.Encrypt = SqlConnectionEncryptOption.Mandatory;
    }

    // Script location discovery.
    //   1. SQL_MIGRATIONS_DIR env var — takes priority; set by ACA Job spec
    //      and by local tooling that runs `dotnet run` from the repo root.
    //   2. ./migrations relative to CWD — the Docker image bakes the SQL
    //      scripts into /app/migrations next to the runner binary so the
    //      default works inside the container.
    //   3. ../migrations relative to the runner assembly — covers running
    //      via `dotnet run --project db/runner` from the repo root, where
    //      CWD is the repo root but the scripts live at db/migrations.
    var scriptsPath = ResolveScriptsPath();

    Log.Information(
        "Starting migrations for {DataSource}/{InitialCatalog} (scripts={ScriptsDir})",
        csb.DataSource, csb.InitialCatalog, scriptsPath);

    // Decide whether *we* need to attach an AAD token manually. If the
    // connection string already carries `Authentication=...` or a SQL login
    // (`User ID=...`) SqlClient handles auth itself — and critically, setting
    // AccessToken in either case throws InvalidOperationException.
    //
    //   • Authentication=Active Directory Default / Managed Identity / etc.
    //         → SqlClient runs its own credential chain, skip our token.
    //   • User ID=sa;Password=…   (local SQL Server container)
    //         → SQL auth, skip our token.
    //   • Neither                  (legacy ACA Job configuration)
    //         → we fetch the token and attach it explicitly.
    string? accessToken = null;
    var sqlClientHandlesAuth =
        csb.Authentication != SqlAuthenticationMethod.NotSpecified
        || !string.IsNullOrEmpty(csb.UserID);

    if (!sqlClientHandlesAuth)
    {
        var credential = new DefaultAzureCredential(
            new DefaultAzureCredentialOptions
            {
                // In ACA Jobs the runner runs under a user-assigned MI; in
                // local dev we fall through to AzureCliCredential. No
                // interactive flows.
                ExcludeInteractiveBrowserCredential = true,
                ExcludeVisualStudioCodeCredential = true,
                ExcludeVisualStudioCredential = true
            });
        var token = await credential.GetTokenAsync(
            new TokenRequestContext(new[] { AccessTokenScope }),
            CancellationToken.None);
        accessToken = token.Token;
    }

    if (!Directory.Exists(scriptsPath))
    {
        Log.Fatal(
            "Scripts directory {ScriptsPath} not found — set {EnvVar} or run from a directory with ./{DirName}",
            scriptsPath, MigrationsDirEnvVar, MigrationsDirName);
        return 3;
    }

    EnsureDatabase.For.SqlDatabase(csb.ConnectionString);

    // Pre-create the journal schema. DbUp's first act is to CREATE TABLE
    // [vp].[SchemaVersions], and SQL Server refuses that with error 2760
    // ("schema does not exist") when the database is brand-new because no
    // migration has run yet to create `vp`. V0001 does create the schema
    // idempotently, but DbUp never reaches V0001 until the journal is
    // writable — classic bootstrap ordering problem. We break the cycle
    // here with a tiny idempotent bootstrap statement.
    await EnsureJournalSchemaAsync(csb.ConnectionString, accessToken, JournalSchemaName);

    // DbUp 6.x removed the Func<IDbConnection> overload on SqlDatabase(...)
    // *and* trimmed SqlConnectionManager to a single (string) constructor —
    // so the idiomatic AAD-token hook is now a bespoke DatabaseConnectionManager
    // wrapped around a DelegateConnectionFactory. DelegateConnectionFactory
    // builds the SqlConnection per migration script, attaching the Managed
    // Identity access token freshly each time. DbUp's default connection
    // lifecycle (open → run script → dispose → next script → open…) makes
    // that cheap even for a long schema history.
    var connectionManager = new AccessTokenSqlConnectionManager(
        csb.ConnectionString, accessToken);

    var upgrader = DeployChanges.To
        .SqlDatabase(connectionManager)
        .WithScriptsFromFileSystem(scriptsPath)
        .WithTransactionPerScript()
        .JournalToSqlTable(JournalSchemaName, JournalTableName)
        .LogTo(new SerilogDbUpLog())
        .Build();

    var result = upgrader.PerformUpgrade();

    if (!result.Successful)
    {
        Log.Fatal(result.Error, "Migration failed on script {Script}", result.ErrorScript?.Name ?? "(unknown)");
        return 1;
    }

    Log.Information(
        "Migration complete. Scripts executed: {Count}",
        result.Scripts?.Count() ?? 0);
    return 0;
}
catch (Exception ex)
{
    Log.Fatal(ex, "Migration runner crashed");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}

// ---------------------------------------------------------------------------
//  Helpers
// ---------------------------------------------------------------------------

/// <summary>
/// Idempotently creates the journal schema on the target database so DbUp's
/// <c>CREATE TABLE [schema].[SchemaVersions]</c> succeeds on a first-ever run.
/// </summary>
/// <remarks>
/// <para>
/// On a brand-new database (e.g. <c>vorespant-test</c>, an ephemeral
/// integration-test database, a feature-branch clone) no migration has run
/// yet, so the schema V0001 normally creates does not exist. DbUp's journal
/// lives inside that schema and is created *before* any migration runs,
/// producing SQL error 2760. We sidestep it with one idempotent DDL statement.
/// </para>
/// <para>
/// <c>CREATE SCHEMA</c> must be the only statement in its batch in SQL Server,
/// which is why the <c>IF NOT EXISTS</c> guard wraps the <c>CREATE</c> in
/// <c>EXEC</c>. V0001 uses the same pattern so re-creation is a no-op.
/// </para>
/// <para>
/// Uses the same auth posture as <see cref="AccessTokenSqlConnectionManager"/>:
/// attach <paramref name="accessToken"/> when one was fetched (legacy ACA Job
/// path), otherwise let SqlClient drive auth via whatever <c>Authentication=</c>
/// or <c>User ID=</c> the connection string carries.
/// </para>
/// </remarks>
static async Task EnsureJournalSchemaAsync(
    string connectionString, string? accessToken, string schemaName)
{
    await using var connection = new SqlConnection(connectionString);
    if (!string.IsNullOrEmpty(accessToken))
    {
        connection.AccessToken = accessToken;
    }
    await connection.OpenAsync();

    await using var command = connection.CreateCommand();
    // @schema is interpolated safely because the value is the compile-time
    // constant `JournalSchemaName`. SQL Server does not accept CREATE SCHEMA
    // with a parameterised name, so dynamic SQL via EXEC is the standard
    // idiom for the IF-NOT-EXISTS pattern.
    command.CommandText =
        $"IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = '{schemaName}') " +
        $"EXEC('CREATE SCHEMA [{schemaName}]');";
    await command.ExecuteNonQueryAsync();
}

static string ResolveScriptsPath()
{
    // 1. Explicit env var — the ACA Job spec and local dev tooling both set
    //    this and it wins unconditionally. Empty / whitespace is treated as
    //    "not set" rather than blowing up on a bad config value.
    var overrideDir = Environment.GetEnvironmentVariable(MigrationsDirEnvVar);
    if (!string.IsNullOrWhiteSpace(overrideDir))
    {
        return Path.GetFullPath(overrideDir);
    }

    // 2. Plain ./migrations — the Docker image layout bakes scripts next to
    //    the runner binary at /app/migrations, so this resolves cleanly
    //    inside the container.
    var cwdCandidate = Path.GetFullPath(MigrationsDirName);
    if (Directory.Exists(cwdCandidate))
    {
        return cwdCandidate;
    }

    // 3. Sibling of the runner project — covers `dotnet run --project
    //    db/runner/Vorespant.Db.Runner.csproj` from the repo root, where
    //    CWD is the repo root but the SQL lives at db/migrations.
    var assemblyDir = AppContext.BaseDirectory;
    var siblingCandidate = Path.GetFullPath(
        Path.Combine(assemblyDir, "..", "..", "..", "..", MigrationsDirName));
    if (Directory.Exists(siblingCandidate))
    {
        return siblingCandidate;
    }

    // Fall through to the CWD-based path so the caller sees a clear "where
    // we looked" in the fatal log line.
    return cwdCandidate;
}


/// <summary>
/// Connection manager that hands DbUp a fresh <see cref="SqlConnection"/>,
/// optionally with an Entra ID access token already attached. DbUp 6.x
/// funnels custom connection creation through
/// <see cref="DatabaseConnectionManager"/> +
/// <see cref="DelegateConnectionFactory"/> — the stock
/// <c>DbUp.SqlServer.SqlConnectionManager</c> in v6 only accepts a plain
/// connection string and has no Func-based constructor we can reuse.
/// </summary>
/// <remarks>
/// <para>
/// When <paramref name="accessToken"/> is <c>null</c> the manager skips the
/// <see cref="SqlConnection.AccessToken"/> assignment and SqlClient itself
/// owns auth — required for connection strings that already carry
/// <c>Authentication=...</c> or a <c>User ID</c> (SqlClient throws
/// <see cref="InvalidOperationException"/> if both AccessToken and a native
/// auth method are configured).
/// </para>
/// <para>
/// When a token is supplied, it is captured once when the runner starts.
/// DbUp runs all migration scripts well inside the default 60-minute token
/// lifetime, so a single snapshot is enough; if that ever changes we refresh
/// via <see cref="DefaultAzureCredential"/> and rebuild the manager.
/// </para>
/// </remarks>
internal sealed class AccessTokenSqlConnectionManager : DatabaseConnectionManager
{
    public AccessTokenSqlConnectionManager(string connectionString, string? accessToken)
        : base(new DelegateConnectionFactory(_ =>
        {
            var connection = new SqlConnection(connectionString);
            if (!string.IsNullOrEmpty(accessToken))
            {
                connection.AccessToken = accessToken;
            }
            return connection;
        }))
    {
    }

    /// <summary>
    /// Splits a script into individual T-SQL batches on <c>GO</c> boundaries.
    /// Mirrors the stock <c>DbUp.SqlServer.SqlConnectionManager</c> behaviour
    /// via the publicly exposed <see cref="SqlCommandSplitter"/> in dbup-core.
    /// The base <see cref="DatabaseConnectionManager"/> declares this abstract
    /// so every provider ships a SQL-dialect-aware splitter; for SQL Server
    /// the dialect is simply "GO on its own line ends a batch".
    /// </summary>
    public override IEnumerable<string> SplitScriptIntoCommands(string scriptContents)
    {
        var splitter = new SqlCommandSplitter();
        return splitter.SplitScriptIntoCommands(scriptContents);
    }
}

/// <summary>
/// Bridges DbUp's logger interface into Serilog so migration output lands in
/// the same structured-JSON pipeline the rest of the services use.
/// </summary>
/// <remarks>
/// DbUp 6.x replaced the three <c>WriteXxx</c> members with a fuller
/// <see cref="IUpgradeLog"/> surface mirroring
/// <c>Microsoft.Extensions.Logging.ILogger</c> (Trace/Debug/Information/
/// Warning/Error, plus an Error overload that accepts an <see cref="Exception"/>).
/// All six members forward straight into Serilog at the matching level —
/// message templates pass through unchanged so structured properties survive.
/// </remarks>
internal sealed class SerilogDbUpLog : IUpgradeLog
{
    public void LogTrace(string format, params object[] args) =>
        Log.Verbose(format, args);

    public void LogDebug(string format, params object[] args) =>
        Log.Debug(format, args);

    public void LogInformation(string format, params object[] args) =>
        Log.Information(format, args);

    public void LogWarning(string format, params object[] args) =>
        Log.Warning(format, args);

    public void LogError(string format, params object[] args) =>
        Log.Error(format, args);

    public void LogError(Exception ex, string format, params object[] args) =>
        Log.Error(ex, format, args);
}
