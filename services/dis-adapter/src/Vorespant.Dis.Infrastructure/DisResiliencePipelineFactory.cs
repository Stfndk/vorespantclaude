using Microsoft.Extensions.Logging;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using Vorespant.Dis.Infrastructure.Metrics;

namespace Vorespant.Dis.Infrastructure;

/// <summary>
/// Builds one <see cref="ResiliencePipeline"/> per DIS upstream. Each pipeline wires
/// the circuit-breaker transition callbacks into <see cref="DisMetrics"/> so the
/// <c>dis_circuit_state</c> gauge reflects real-time breaker state.
/// </summary>
/// <remarks>
/// <para>
/// Strategy layering (outer → inner):
/// <list type="number">
/// <item><description><b>Timeout</b> — 10s per attempt. Caps a slow upstream from burning budget.</description></item>
/// <item><description><b>Retry</b> — 3 attempts, exponential backoff + jitter. Handles transient HTTP + timeout + short-circuit.</description></item>
/// <item><description><b>Circuit breaker</b> — opens when ≥50% of ≥5 calls fail in a 30s window, stays open 60s.</description></item>
/// </list>
/// </para>
/// <para>
/// One factory is registered per process (singleton). Pipelines returned from
/// <see cref="Build"/> are safe to cache and reuse — Polly pipelines are thread-safe
/// and stateful (the circuit's failure counter is shared across callers, which is
/// exactly what we want for a per-upstream breaker).
/// </para>
/// </remarks>
public sealed class DisResiliencePipelineFactory
{
    private readonly DisMetrics _metrics;
    private readonly ILogger<DisResiliencePipelineFactory> _logger;

    /// <summary>
    /// Creates the factory.
    /// </summary>
    /// <param name="metrics">Sink for circuit-state transition events.</param>
    /// <param name="logger">Logger used for breaker lifecycle events.</param>
    public DisResiliencePipelineFactory(
        DisMetrics metrics,
        ILogger<DisResiliencePipelineFactory> logger)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(logger);
        _metrics = metrics;
        _logger = logger;
    }

    /// <summary>
    /// Builds a pipeline tagged with the given upstream name. The upstream tag is
    /// used both for metric tagging (<c>upstream</c> dimension) and in log events.
    /// </summary>
    /// <param name="upstream">Upstream identifier — <c>navision</c>, <c>tomra</c>, <c>zylinc</c>, <c>crm</c>.</param>
    public ResiliencePipeline Build(string upstream)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(upstream);

        // Seed the gauge at closed so dashboards show the upstream even before the
        // first breaker transition.
        _metrics.SetCircuitState(upstream, DisMetrics.StateClosed);

        return new ResiliencePipelineBuilder()
            .AddTimeout(new TimeoutStrategyOptions
            {
                Timeout = TimeSpan.FromSeconds(10),
                Name = $"dis-timeout-{upstream}",
            })
            .AddRetry(new RetryStrategyOptions
            {
                Name = $"dis-retry-{upstream}",
                ShouldHandle = new PredicateBuilder()
                    .Handle<HttpRequestException>()
                    .Handle<TimeoutRejectedException>()
                    .Handle<BrokenCircuitException>(),
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(200),
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                Name = $"dis-breaker-{upstream}",
                ShouldHandle = new PredicateBuilder()
                    .Handle<HttpRequestException>()
                    .Handle<TimeoutRejectedException>(),
                FailureRatio = 0.5,
                MinimumThroughput = 5,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = TimeSpan.FromSeconds(60),
                OnOpened = args =>
                {
                    _metrics.SetCircuitState(upstream, DisMetrics.StateOpen);
                    _logger.LogWarning(
                        "DIS circuit OPENED for upstream {Upstream} — break duration {BreakSeconds}s",
                        upstream,
                        args.BreakDuration.TotalSeconds);
                    return ValueTask.CompletedTask;
                },
                OnClosed = args =>
                {
                    _metrics.SetCircuitState(upstream, DisMetrics.StateClosed);
                    _logger.LogInformation(
                        "DIS circuit CLOSED for upstream {Upstream} — upstream healthy again",
                        upstream);
                    return ValueTask.CompletedTask;
                },
                OnHalfOpened = args =>
                {
                    _metrics.SetCircuitState(upstream, DisMetrics.StateHalfOpen);
                    _logger.LogInformation(
                        "DIS circuit HALF-OPEN for upstream {Upstream} — probing",
                        upstream);
                    return ValueTask.CompletedTask;
                },
            })
            .Build();
    }
}
