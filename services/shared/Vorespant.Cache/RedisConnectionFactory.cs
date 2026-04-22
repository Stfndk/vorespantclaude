using Azure.Core;
using Azure.Identity;
using Microsoft.Azure.StackExchangeRedis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Vorespant.Cache;

/// <summary>
/// Creates and caches the process-wide <see cref="IConnectionMultiplexer"/>
/// used by <see cref="RedisCacheService"/>.
/// </summary>
/// <remarks>
/// <para>
/// StackExchange.Redis requires a singleton multiplexer per process — each
/// multiplexer manages its own connection pool. Scoped or transient lifetime
/// would exhaust TCP ports and trigger <c>SocketException</c>s under load.
/// </para>
/// <para>
/// When the connection string does not carry a password / access key, the
/// factory configures <c>ConfigureForAzureWithTokenCredentialAsync</c> using
/// <see cref="DefaultAzureCredential"/>. The Microsoft.Azure.StackExchangeRedis
/// helper owns token refresh + re-auth on reconnection; we don't reimplement
/// those loops.
/// </para>
/// <para>
/// Local development (SA-auth against docker-compose Redis) is supported by
/// passing a connection string that already contains a password — the factory
/// detects that and skips Entra wiring.
/// </para>
/// </remarks>
public interface IRedisConnectionFactory
{
    /// <summary>
    /// Resolves the shared <see cref="IConnectionMultiplexer"/>, creating and
    /// connecting it on first call. Subsequent calls return the cached instance.
    /// </summary>
    Task<IConnectionMultiplexer> GetAsync(CancellationToken ct = default);
}

/// <inheritdoc />
public sealed class RedisConnectionFactory : IRedisConnectionFactory, IAsyncDisposable
{
    private readonly VorespantCacheOptions _options;
    private readonly string _rawConnectionString;
    private readonly TokenCredential _credential;
    private readonly ILogger<RedisConnectionFactory> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IConnectionMultiplexer? _multiplexer;

    public RedisConnectionFactory(
        IOptions<VorespantCacheOptions> options,
        Microsoft.Extensions.Configuration.IConfiguration configuration,
        ILogger<RedisConnectionFactory> log)
        : this(options,
               ResolveConnectionString(options.Value, configuration),
               new DefaultAzureCredential(new DefaultAzureCredentialOptions
               {
                   ExcludeInteractiveBrowserCredential = true,
                   ExcludeVisualStudioCodeCredential = true,
                   ExcludeVisualStudioCredential = true,
               }),
               log)
    {
    }

    /// <summary>
    /// Test-seam constructor — lets tests inject a pre-built credential + a
    /// specific connection string without reaching into configuration.
    /// </summary>
    public RedisConnectionFactory(
        IOptions<VorespantCacheOptions> options,
        string connectionString,
        TokenCredential credential,
        ILogger<RedisConnectionFactory> log)
    {
        _options = options.Value;
        _rawConnectionString = connectionString;
        _credential = credential;
        _log = log;
    }

    /// <inheritdoc />
    public async Task<IConnectionMultiplexer> GetAsync(CancellationToken ct = default)
    {
        if (_multiplexer is { IsConnected: true })
        {
            return _multiplexer;
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_multiplexer is { IsConnected: true })
            {
                return _multiplexer;
            }

            var config = ConfigurationOptions.Parse(_rawConnectionString);
            config.AbortOnConnectFail = false;
            config.ConnectTimeout = (int)_options.OperationTimeout.TotalMilliseconds * 2;
            config.SyncTimeout = (int)_options.OperationTimeout.TotalMilliseconds;
            config.AsyncTimeout = (int)_options.OperationTimeout.TotalMilliseconds;
            config.ClientName = $"vorespant-{_options.Environment}";

            // No password / no user → treat the instance as Entra-auth-only.
            // The helper fetches a token and wires refresh-on-reconnect.
            if (string.IsNullOrEmpty(config.Password) && string.IsNullOrEmpty(config.User))
            {
                await config.ConfigureForAzureWithTokenCredentialAsync(_credential).ConfigureAwait(false);
                _log.LogInformation("Redis multiplexer configured for Entra auth via DefaultAzureCredential.");
            }
            else
            {
                _log.LogInformation("Redis multiplexer using access-key auth (connection string contains password).");
            }

            _multiplexer = await ConnectionMultiplexer.ConnectAsync(config).ConfigureAwait(false);
            _multiplexer.ConnectionFailed += (_, e) =>
                _log.LogWarning(e.Exception, "Redis connection failed — {FailureType}", e.FailureType);
            _multiplexer.ConnectionRestored += (_, _) =>
                _log.LogInformation("Redis connection restored.");

            return _multiplexer;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string ResolveConnectionString(
        VorespantCacheOptions options,
        Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        var raw = configuration[options.ConnectionStringKey];
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException(
                $"Redis connection string not configured — set '{options.ConnectionStringKey}' " +
                "(typically from the ACA secret reference to Key Vault 'ConnectionString-Redis').");
        }
        return raw;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_multiplexer is not null)
        {
            await _multiplexer.DisposeAsync().ConfigureAwait(false);
        }
        _gate.Dispose();
    }
}
