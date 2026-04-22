using System.Net.Sockets;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using StackExchange.Redis;

namespace Vorespant.Cache;

/// <summary>
/// Shared Polly resilience pipeline for every call into StackExchange.Redis.
/// </summary>
/// <remarks>
/// <para>
/// The pipeline is deliberately short — Redis is a cache, so slow-path errors
/// should surface fast and the caller should fall back to the source-of-truth
/// (Azure SQL) rather than block. Two retries on transient connection faults
/// with a 200 ms backoff, followed by a circuit breaker that opens after five
/// consecutive failures for thirty seconds.
/// </para>
/// <para>
/// Intentionally narrow exception set: we only retry on network-shaped errors
/// (<see cref="RedisConnectionException"/>, <see cref="RedisTimeoutException"/>,
/// <see cref="SocketException"/>). A <see cref="RedisServerException"/> is a
/// semantic error (bad command, MOVED response, auth failure) — retrying it
/// would be noise at best, masking real bugs at worst.
/// </para>
/// </remarks>
public static class CachePolicy
{
    /// <summary>Shared pipeline reused across all consumers. Polly pipelines are thread-safe.</summary>
    public static readonly ResiliencePipeline Pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder()
                .Handle<RedisConnectionException>()
                .Handle<RedisTimeoutException>()
                .Handle<SocketException>(),
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(200),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
        })
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            ShouldHandle = new PredicateBuilder()
                .Handle<RedisConnectionException>()
                .Handle<RedisTimeoutException>()
                .Handle<SocketException>(),
            FailureRatio = 0.5,
            MinimumThroughput = 5,
            SamplingDuration = TimeSpan.FromSeconds(10),
            BreakDuration = TimeSpan.FromSeconds(30),
        })
        .Build();
}
