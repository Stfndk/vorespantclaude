using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Vorespant.Dis.Infrastructure.Metrics;

namespace Vorespant.Dis.Infrastructure;

/// <summary>
/// Back-compat shim that builds a single unnamed DIS resilience pipeline. New code
/// should prefer <see cref="DisResiliencePipelineFactory"/> so each upstream gets
/// its own circuit breaker and its state is reflected in the
/// <c>dis_circuit_state</c> metric.
/// </summary>
/// <remarks>
/// Retained because the DI container registers a <see cref="DisResiliencePipelineFactory"/>
/// only when real DIS clients are configured; call sites that just want a pipeline
/// for local experiments or smoke tests can still call <see cref="Build"/>.
/// </remarks>
public static class DisResiliencePipeline
{
    /// <summary>
    /// Builds a default pipeline wired to a throwaway <see cref="DisMetrics"/> sink.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 3 retries (exponential + jitter) · circuit breaker (5 failures / 30s → open 60s) · 10s timeout.
    /// </para>
    /// <para>
    /// The <see cref="DisMetrics"/> instance created here is isolated from the DI
    /// container — so metric emissions from this pipeline will not reach the main
    /// OTEL exporter. That is fine for the smoke-test use case but a second reason
    /// to prefer <see cref="DisResiliencePipelineFactory"/> in production code.
    /// </para>
    /// </remarks>
    public static ResiliencePipeline Build() =>
        new DisResiliencePipelineFactory(
                new DisMetrics(),
                NullLogger<DisResiliencePipelineFactory>.Instance)
            .Build("default");
}
