using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Respawn;
using Respawn.Graph;
using Vorespant.Data;
using Vorespant.Data.DependencyInjection;
using Vorespant.Data.Repositories;

namespace Vorespant.Data.IntegrationTests.Fixtures;

/// <summary>
/// Shared xUnit collection fixture that boots a DI container wired to a real
/// Azure SQL / local SQL Server database, verifies reachability, and provides
/// a Respawn checkpoint that tests call to wipe <c>vp.*</c> tables between
/// runs.
/// </summary>
/// <remarks>
/// <para>
/// The fixture reads <c>TEST_SQL_CONNECTION</c> from environment variables.
/// When unset, <see cref="IsAvailable"/> is <see langword="false"/> and
/// tests skip themselves via <c>Skip.IfNot(fixture.IsAvailable, …)</c> so
/// `dotnet test` stays green in environments that don't have a database
/// reachable (the sandbox, a developer's first checkout).
/// </para>
/// <para>
/// Respawn is configured to keep <c>vp.SchemaVersions</c> intact — the DbUp
/// journal — and to ignore the seeded lookup rows (<c>vp.Role</c>,
/// <c>vp.ContentMetadata</c> content-type = holiday / deposit-tariff) so
/// the seed state from V0002 isn't clobbered between tests.
/// </para>
/// </remarks>
public sealed class TestDatabaseFixture : IAsyncLifetime
{
    private const string EnvVarName = "TEST_SQL_CONNECTION";

    private Respawner? _respawner;
    private string? _rawConnectionString;
    private ServiceProvider? _services;

    /// <summary>
    /// <see langword="true"/> when a database connection was established during
    /// <see cref="InitializeAsync"/>. Tests should skip themselves otherwise.
    /// </summary>
    public bool IsAvailable { get; private set; }

    /// <summary>
    /// DI scope for the current test run. Resolve repositories + factory from here.
    /// Throws if <see cref="IsAvailable"/> is <see langword="false"/>.
    /// </summary>
    public IServiceProvider Services =>
        _services ?? throw new InvalidOperationException(
            "Test database is not available — check TEST_SQL_CONNECTION.");

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        _rawConnectionString = Environment.GetEnvironmentVariable(EnvVarName);
        if (string.IsNullOrWhiteSpace(_rawConnectionString))
        {
            IsAvailable = false;
            return;
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SQL_CONNECTION"] = _rawConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
        services.AddVorespantData(config, o =>
        {
            o.ApplicationName = "vorespant-data-integration-tests";
        });

        _services = services.BuildServiceProvider();

        try
        {
            var factory = _services.GetRequiredService<ISqlConnectionFactory>();
            using var probe = await factory.CreateAsync().ConfigureAwait(false);
            if (probe.State != ConnectionState.Open)
            {
                IsAvailable = false;
                return;
            }
        }
        catch (SqlException)
        {
            // Treat any SQL-side failure as "database not available" — tests skip.
            IsAvailable = false;
            return;
        }

        _respawner = await Respawner.CreateAsync(
            _rawConnectionString,
            new RespawnerOptions
            {
                SchemasToInclude = new[] { "vp" },
                TablesToIgnore = new[]
                {
                    // DbUp journal — wiping this breaks the migration contract.
                    new Table("vp", "SchemaVersions"),
                    // V0002 seeds — keep these between tests.
                    new Table("vp", "Role"),
                    new Table("vp", "ContentMetadata"),
                },
                WithReseed = true,
            }).ConfigureAwait(false);

        IsAvailable = true;
    }

    /// <summary>
    /// Resets the <c>vp.*</c> table state (excluding the ignored list) back to
    /// the Respawn checkpoint. Call at the start of each test or inside
    /// <see cref="IAsyncLifetime.InitializeAsync"/> on per-class fixtures.
    /// </summary>
    public async Task ResetAsync()
    {
        if (_respawner is null || _rawConnectionString is null)
        {
            return;
        }
        await _respawner.ResetAsync(_rawConnectionString).ConfigureAwait(false);
    }

    /// <summary>Resolves a repository from the fixture's DI scope.</summary>
    public T GetRepository<T>() where T : class => Services.GetRequiredService<T>();

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>
/// xUnit collection marker so every integration test class shares a single
/// <see cref="TestDatabaseFixture"/> instance per test run.
/// </summary>
[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<TestDatabaseFixture>
{
    public const string Name = "VorespantDatabase";
}
