namespace Vorespant.Cache;

/// <summary>
/// Configuration options for <see cref="RedisCacheService"/>.
/// </summary>
/// <remarks>
/// Bound from configuration section <c>VorespantCache</c> by
/// <see cref="DependencyInjection.ServiceCollectionExtensions.AddVorespantCache"/>.
/// Sensible defaults are suitable for production; tests override the factory directly.
/// </remarks>
public sealed record VorespantCacheOptions
{
    /// <summary>
    /// Configuration key that carries the Redis connection string (host, port, SSL).
    /// Resolved from <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>;
    /// the string may be user-supplied access-key form (local dev) or Entra-auth-only
    /// form (<c>host:6380,ssl=true</c>) with the token wired by the connection factory.
    /// </summary>
    public string ConnectionStringKey { get; init; } = "REDIS_CONNECTION";

    /// <summary>
    /// Prefix applied to every key before it's written or read. Keeps environments
    /// isolated when they (unexpectedly) share a multiplexer.
    /// </summary>
    public string KeyPrefix { get; init; } = "vp";

    /// <summary>
    /// Environment name used in the key namespace (<c>vp:{env}:…</c>). Typically
    /// set from <c>ASPNETCORE_ENVIRONMENT</c> by the DI extension.
    /// </summary>
    public string Environment { get; init; } = "dev";

    /// <summary>
    /// Entra token scope used when the connection string is AAD-auth-only. The
    /// value is fixed by Azure Cache for Redis; exposed here for future-proofing.
    /// </summary>
    public string TokenScope { get; init; } = "https://redis.azure.com/.default";

    /// <summary>How long <see cref="RedisCacheService.GetOrSetAsync"/> TTLs default to if a caller passes <see cref="TimeSpan.Zero"/>.</summary>
    public TimeSpan DefaultTtl { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Upper bound on how long a single Redis operation is allowed to block.</summary>
    public TimeSpan OperationTimeout { get; init; } = TimeSpan.FromSeconds(3);
}
