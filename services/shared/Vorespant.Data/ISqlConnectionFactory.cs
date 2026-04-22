using System.Data;
using Azure.Core;
using Azure.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Vorespant.Data;

/// <summary>
/// Creates open <see cref="IDbConnection"/> instances pointing at the Vores Pant
/// Azure SQL database.
/// </summary>
/// <remarks>
/// The factory is the only place in a service where a <see cref="SqlConnection"/>
/// is constructed — every repository consumes it. That keeps connection-string
/// rewrites, encryption enforcement, and access-token acquisition in a single
/// testable surface.
/// </remarks>
public interface ISqlConnectionFactory
{
    /// <summary>
    /// Creates and opens a SQL connection using the configured connection string
    /// and (when the string does not carry SQL-auth credentials) an AAD access
    /// token minted via <see cref="DefaultAzureCredential"/>.
    /// </summary>
    /// <param name="ct">Cancellation token — cancels both token acquisition and <c>OpenAsync</c>.</param>
    /// <returns>An open <see cref="IDbConnection"/>. Caller owns disposal.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when no connection string is configured.
    /// </exception>
    /// <exception cref="Azure.Identity.AuthenticationFailedException">
    /// Thrown when the AAD credential chain cannot mint a token (e.g. missing MI,
    /// expired <c>az login</c>).
    /// </exception>
    Task<IDbConnection> CreateAsync(CancellationToken ct = default);
}

/// <summary>
/// Configuration object bound from <c>VorespantData</c> configuration section
/// plus the <c>SQL_CONNECTION</c> / <c>ConnectionStrings:Default</c> fallbacks.
/// </summary>
public sealed class VorespantDataOptions
{
    /// <summary>
    /// Name of the connection-string configuration key the factory reads.
    /// Defaults to <c>SQL_CONNECTION</c> to line up with the ACA secret-ref wiring.
    /// </summary>
    public string ConnectionStringKey { get; init; } = "SQL_CONNECTION";

    /// <summary>
    /// Application name stamped onto every connection. Surfaces in SQL DMVs,
    /// Extended Events, and Azure Monitor — set to the service short-name
    /// (e.g. <c>vorespant-api</c>).
    /// </summary>
    /// <remarks>
    /// Regular <c>set</c> accessor (not <c>init</c>) because hosts typically
    /// override this via <c>services.Configure&lt;VorespantDataOptions&gt;(opts =&gt; opts.ApplicationName = ...)</c>
    /// to stamp their own service name after the default options instance is
    /// materialised. Init-only would reject that assignment at compile time.
    /// </remarks>
    public string ApplicationName { get; set; } = "vorespant-service";

    /// <summary>
    /// Token scope used when acquiring an AAD access token for Azure SQL.
    /// Should never need to change.
    /// </summary>
    public string TokenScope { get; init; } = "https://database.windows.net/.default";

    /// <summary>
    /// Connection timeout in seconds. Bumped from the default 15s because
    /// private-endpoint DNS warm-up can tip cold connections over that threshold.
    /// </summary>
    public int ConnectTimeoutSeconds { get; init; } = 30;
}

/// <inheritdoc />
public sealed class SqlConnectionFactory : ISqlConnectionFactory, IDisposable
{
    private readonly string _connectionString;
    private readonly bool _useAadToken;
    private readonly VorespantDataOptions _options;
    private readonly TokenCredential _credential;
    private readonly ILogger<SqlConnectionFactory> _logger;

    // Cache the access token for its lifetime to avoid a full credential round-trip
    // on every connection. AAD tokens for database.windows.net are valid for ~60
    // minutes; we refresh two minutes early to avoid handing a freshly-expiring
    // token to a long-running open.
    private static readonly TimeSpan TokenRefreshSkew = TimeSpan.FromMinutes(2);
    private AccessToken _cachedToken;
    private readonly SemaphoreSlim _tokenRefreshLock = new(1, 1);

    /// <summary>
    /// Production constructor — resolves the connection string from configuration,
    /// forces Encrypt=Strict, and sets up <see cref="DefaultAzureCredential"/> as
    /// the token source for AAD auth.
    /// </summary>
    public SqlConnectionFactory(
        IConfiguration configuration,
        IOptions<VorespantDataOptions> options,
        ILogger<SqlConnectionFactory> logger)
        : this(
            configuration,
            options,
            logger,
            new DefaultAzureCredential(new DefaultAzureCredentialOptions
            {
                // Never show an interactive prompt — services run unattended.
                ExcludeInteractiveBrowserCredential = true,
                ExcludeVisualStudioCodeCredential = true,
                ExcludeVisualStudioCredential = true,
            }))
    {
    }

    /// <summary>
    /// Test-seam constructor — allows injecting a fake <see cref="TokenCredential"/>
    /// so integration tests can run without an Azure identity in context.
    /// </summary>
    /// <remarks>
    /// Not for production use. Kept <c>internal</c>-equivalent by its unusual
    /// signature: production code never passes a custom credential.
    /// </remarks>
    public SqlConnectionFactory(
        IConfiguration configuration,
        IOptions<VorespantDataOptions> options,
        ILogger<SqlConnectionFactory> logger,
        TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(credential);

        _options = options.Value;
        _logger = logger;
        _credential = credential;

        var raw = configuration[_options.ConnectionStringKey]
                 ?? configuration.GetConnectionString("Default")
                 ?? throw new InvalidOperationException(
                     $"No SQL connection string configured. Expected configuration key '{_options.ConnectionStringKey}' or ConnectionStrings:Default.");

        var csb = new SqlConnectionStringBuilder(raw)
        {
            Encrypt = SqlConnectionEncryptOption.Strict,
            TrustServerCertificate = false,
            // MARS off — services should use explicit transactions, not nested readers.
            MultipleActiveResultSets = false,
            ConnectTimeout = _options.ConnectTimeoutSeconds,
            ApplicationName = _options.ApplicationName,
        };

        // If the connection string carries SQL-auth creds (local docker-compose
        // only — Azure SQL is AAD-only), skip token injection entirely.
        _useAadToken =
            string.IsNullOrEmpty(csb.UserID) &&
            string.IsNullOrEmpty(csb.Password) &&
            !csb.IntegratedSecurity;

        _connectionString = csb.ConnectionString;
    }

    /// <inheritdoc />
    public async Task<IDbConnection> CreateAsync(CancellationToken ct = default)
    {
        var connection = new SqlConnection(_connectionString);

        if (_useAadToken)
        {
            var token = await GetAccessTokenAsync(ct).ConfigureAwait(false);
            connection.AccessToken = token.Token;
        }

        try
        {
            await connection.OpenAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return connection;
    }

    private async Task<AccessToken> GetAccessTokenAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (_cachedToken.Token is { Length: > 0 } && _cachedToken.ExpiresOn - TokenRefreshSkew > now)
        {
            return _cachedToken;
        }

        await _tokenRefreshLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Double-check after acquiring the lock — another caller may have
            // refreshed while we were queued.
            if (_cachedToken.Token is { Length: > 0 } && _cachedToken.ExpiresOn - TokenRefreshSkew > DateTimeOffset.UtcNow)
            {
                return _cachedToken;
            }

            _logger.LogDebug("Acquiring Azure SQL access token (scope {Scope})", _options.TokenScope);
            var context = new TokenRequestContext(new[] { _options.TokenScope });
            _cachedToken = await _credential.GetTokenAsync(context, ct).ConfigureAwait(false);
            _logger.LogDebug("Azure SQL token acquired — expires {ExpiresOn:u}", _cachedToken.ExpiresOn);
            return _cachedToken;
        }
        finally
        {
            _tokenRefreshLock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _tokenRefreshLock.Dispose();
    }
}
