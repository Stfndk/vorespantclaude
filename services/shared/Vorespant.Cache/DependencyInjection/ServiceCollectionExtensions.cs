using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Vorespant.Cache.DependencyInjection;

/// <summary>
/// DI extensions for wiring <see cref="ICacheService"/> into a service host.
/// </summary>
public static class ServiceCollectionExtensions
{
    // Hoisted out of the AddCheck call — CA1861 flags new[] literals at
    // registration sites. The array is effectively constant, so one allocation
    // shared across all callers is correct.
    private static readonly string[] CacheHealthTags = ["ready", "cache"];

    /// <summary>
    /// Registers <see cref="ICacheService"/> backed by a singleton
    /// <see cref="IRedisConnectionFactory"/>. Also registers the health check
    /// tag "cache" so ASP.NET Core's <c>/health/ready</c> endpoint picks it up.
    /// </summary>
    /// <param name="services">Target service collection.</param>
    /// <param name="configuration">Host configuration — source of
    ///   <c>VorespantCache:ConnectionStringKey</c> + the resolved connection string.</param>
    /// <param name="configureOptions">Optional override for
    ///   <see cref="VorespantCacheOptions"/>.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddVorespantCache(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<VorespantCacheOptions>? configureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var builder = services.AddOptions<VorespantCacheOptions>().Bind(configuration.GetSection("VorespantCache"));
        if (configureOptions is not null)
        {
            builder.Configure(configureOptions);
        }

        services.AddSingleton<IRedisConnectionFactory, RedisConnectionFactory>();
        services.AddSingleton<ICacheService, RedisCacheService>();

        // Health check — wires through to /health/ready when the host uses
        // MapHealthChecks("/health/ready", predicate: hc => hc.Tags.Contains("ready")).
        services.AddHealthChecks()
            .AddCheck<RedisHealthCheck>(
                name: "redis",
                failureStatus: HealthStatus.Unhealthy,
                tags: CacheHealthTags);

        return services;
    }
}

/// <summary>
/// Health check that issues a Redis PING. Unhealthy when Redis is unreachable
/// or the round-trip exceeds <see cref="VorespantCacheOptions.OperationTimeout"/>.
/// </summary>
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly ICacheService _cache;

    public RedisHealthCheck(ICacheService cache) => _cache = cache;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var ok = await _cache.PingAsync(cancellationToken).ConfigureAwait(false);
            return ok
                ? HealthCheckResult.Healthy("Redis PING returned within the operation timeout.")
                : HealthCheckResult.Unhealthy("Redis PING exceeded the operation timeout.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis PING threw.", ex);
        }
    }
}
