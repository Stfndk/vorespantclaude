using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using StackExchange.Redis;

namespace Vorespant.Cache;

/// <summary>
/// Thin, cache-aside contract over Redis. Consumers never see
/// <see cref="IConnectionMultiplexer"/>; all failures degrade gracefully
/// — a Redis outage falls back to the caller's factory lambda which hits
/// Azure SQL.
/// </summary>
public interface ICacheService
{
    /// <summary>Read a cached value. Returns <see langword="default"/> on miss or outage.</summary>
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);

    /// <summary>Write a value with a TTL. Swallows outage-class failures.</summary>
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default);

    /// <summary>
    /// Read-through helper: return the cached value if present, otherwise run
    /// <paramref name="factory"/>, cache the result, and return it. On Redis
    /// outage the factory is still run — correctness beats cache hit-ratio.
    /// </summary>
    Task<T> GetOrSetAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default);

    /// <summary>Remove a key. Idempotent.</summary>
    Task RemoveAsync(string key, CancellationToken ct = default);

    /// <summary>
    /// Atomic SET-IF-NOT-EXISTS — used for request-idempotency keys and simple
    /// distributed locks. Returns <see langword="true"/> when the value was
    /// stored (i.e. the caller "owns" the key), <see langword="false"/> when a
    /// prior value already existed. Returns <see langword="true"/> on outage to
    /// avoid blocking: idempotency semantics are advisory when Redis is down.
    /// </summary>
    Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan ttl, CancellationToken ct = default);

    /// <summary>PING the server. Used by the <c>/health/ready</c> probe.</summary>
    Task<bool> PingAsync(CancellationToken ct = default);

    /// <summary>
    /// Prefix a scoped key with the namespace header
    /// (<c>{prefix}:{env}:…</c>) consistent with the DRS keyspace conventions.
    /// </summary>
    string BuildKey(string scopedKey);
}

/// <summary>
/// Redis-backed cache. Keys are namespaced <c>vp:{env}:{scope}:{entity}:{id}</c>;
/// callers that pass a pre-namespaced key via <see cref="BuildKey"/> get the
/// prefix applied once.
/// </summary>
/// <remarks>
/// <para>
/// Every public method routes through <see cref="CachePolicy.Pipeline"/>. When
/// the pipeline's circuit breaker is open the call returns the "degraded"
/// result (miss / no-op / true) without touching Redis — essential so a Redis
/// outage doesn't take the API down.
/// </para>
/// <para>
/// Values are JSON-serialised with the web-default options (<see cref="JsonSerializerDefaults.Web"/>).
/// If a callsite needs a different contract (e.g. UPPER_SNAKE), expose a
/// per-call overload rather than mutating the shared <see cref="JsonSerializerOptions"/>.
/// </para>
/// </remarks>
public sealed class RedisCacheService : ICacheService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IRedisConnectionFactory _factory;
    private readonly VorespantCacheOptions _options;
    private readonly ILogger<RedisCacheService> _log;

    public RedisCacheService(
        IRedisConnectionFactory factory,
        IOptions<VorespantCacheOptions> options,
        ILogger<RedisCacheService> log)
    {
        _factory = factory;
        _options = options.Value;
        _log = log;
    }

    /// <inheritdoc />
    public string BuildKey(string scopedKey) =>
        $"{_options.KeyPrefix}:{_options.Environment}:{scopedKey}";

    /// <inheritdoc />
    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        try
        {
            return await CachePolicy.Pipeline.ExecuteAsync(async token =>
            {
                var db = (await _factory.GetAsync(token).ConfigureAwait(false)).GetDatabase();
                var value = await db.StringGetAsync(key).ConfigureAwait(false);
                return value.IsNullOrEmpty ? default : JsonSerializer.Deserialize<T>(value!, Json);
            }, ct).ConfigureAwait(false);
        }
        catch (BrokenCircuitException)
        {
            _log.LogDebug("Redis circuit open — bypass cache read for {Key}", key);
            return default;
        }
        catch (Exception ex) when (IsOutage(ex))
        {
            _log.LogWarning(ex, "Redis unavailable — bypass cache read for {Key}", key);
            return default;
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default)
    {
        var effectiveTtl = ttl == TimeSpan.Zero ? _options.DefaultTtl : ttl;
        try
        {
            await CachePolicy.Pipeline.ExecuteAsync(async token =>
            {
                var db = (await _factory.GetAsync(token).ConfigureAwait(false)).GetDatabase();
                await db.StringSetAsync(key, JsonSerializer.Serialize(value, Json), effectiveTtl).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (BrokenCircuitException)
        {
            _log.LogDebug("Redis circuit open — skip cache write for {Key}", key);
        }
        catch (Exception ex) when (IsOutage(ex))
        {
            _log.LogWarning(ex, "Redis unavailable — skip cache write for {Key}", key);
        }
    }

    /// <inheritdoc />
    public async Task<T> GetOrSetAsync<T>(
        string key,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> factory,
        CancellationToken ct = default)
    {
        var cached = await GetAsync<T>(key, ct).ConfigureAwait(false);
        if (cached is not null)
        {
            return cached;
        }

        var fresh = await factory(ct).ConfigureAwait(false);
        // Only cache non-null results — nulls typically mean "not found" and
        // we don't want to persist negative results (callers decide).
        if (fresh is not null)
        {
            await SetAsync(key, fresh, ttl, ct).ConfigureAwait(false);
        }
        return fresh;
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        try
        {
            await CachePolicy.Pipeline.ExecuteAsync(async token =>
            {
                var db = (await _factory.GetAsync(token).ConfigureAwait(false)).GetDatabase();
                await db.KeyDeleteAsync(key).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (BrokenCircuitException)
        {
            _log.LogDebug("Redis circuit open — skip delete for {Key}", key);
        }
        catch (Exception ex) when (IsOutage(ex))
        {
            _log.LogWarning(ex, "Redis unavailable — skip delete for {Key}", key);
        }
    }

    /// <inheritdoc />
    public async Task<bool> SetIfNotExistsAsync(string key, string value, TimeSpan ttl, CancellationToken ct = default)
    {
        try
        {
            return await CachePolicy.Pipeline.ExecuteAsync(async token =>
            {
                var db = (await _factory.GetAsync(token).ConfigureAwait(false)).GetDatabase();
                return await db.StringSetAsync(key, value, ttl, When.NotExists).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (BrokenCircuitException)
        {
            _log.LogDebug("Redis circuit open — SET NX bypassed for {Key}", key);
            return true;
        }
        catch (Exception ex) when (IsOutage(ex))
        {
            _log.LogWarning(ex, "Redis unavailable — SET NX bypassed for {Key}", key);
            return true;
        }
    }

    /// <inheritdoc />
    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        try
        {
            return await CachePolicy.Pipeline.ExecuteAsync(async token =>
            {
                var conn = await _factory.GetAsync(token).ConfigureAwait(false);
                var latency = await conn.GetDatabase().PingAsync().ConfigureAwait(false);
                return latency < _options.OperationTimeout;
            }, ct).ConfigureAwait(false);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsOutage(Exception ex) =>
        ex is RedisConnectionException
            or RedisTimeoutException
            or System.Net.Sockets.SocketException;
}
