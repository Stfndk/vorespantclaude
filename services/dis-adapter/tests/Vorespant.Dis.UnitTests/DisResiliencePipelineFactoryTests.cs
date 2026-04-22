using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Vorespant.Dis.Infrastructure;
using Vorespant.Dis.Infrastructure.Metrics;
using Xunit;

namespace Vorespant.Dis.UnitTests;

/// <summary>
/// Covers <see cref="DisResiliencePipelineFactory"/>'s circuit-state callbacks.
/// Drives real failures through a real Polly pipeline and asserts the
/// <see cref="DisMetrics"/> gauge moves as expected.
/// </summary>
public sealed class DisResiliencePipelineFactoryTests
{
    [Fact]
    public void Pipeline_Seeds_Gauge_At_Closed_On_Build()
    {
        using var metrics = new DisMetrics();
        var sut = new DisResiliencePipelineFactory(
            metrics,
            NullLogger<DisResiliencePipelineFactory>.Instance);

        _ = sut.Build("navision");

        ReadGauge(metrics, "navision").Should().Be(DisMetrics.StateClosed);
    }

    [Fact]
    public async Task Repeated_Failures_Open_The_Circuit_And_Update_Gauge()
    {
        using var metrics = new DisMetrics();
        var sut = new DisResiliencePipelineFactory(
            metrics,
            NullLogger<DisResiliencePipelineFactory>.Instance);
        var pipeline = sut.Build("tomra");

        // Pipeline retries 3 times per attempt, so 5 BrokenCircuitException-worthy
        // HttpRequestExceptions require multiple outer attempts. We force enough
        // failures to satisfy the 50% / 5-call threshold in the 30s sampling window.
        for (var i = 0; i < 10; i++)
        {
            try
            {
                await pipeline.ExecuteAsync<int>(_ => throw new HttpRequestException("boom"));
            }
            catch (Exception ex) when (ex is HttpRequestException or BrokenCircuitException or TimeoutRejectedException)
            {
                // Expected — the pipeline is supposed to throw.
            }
        }

        ReadGauge(metrics, "tomra").Should().Be(DisMetrics.StateOpen,
            "5+ failures in the sampling window must flip the breaker");
    }

    [Fact]
    public void Pipelines_Are_Isolated_Between_Upstreams()
    {
        using var metrics = new DisMetrics();
        var sut = new DisResiliencePipelineFactory(
            metrics,
            NullLogger<DisResiliencePipelineFactory>.Instance);

        _ = sut.Build("navision");
        _ = sut.Build("tomra");
        _ = sut.Build("zylinc");
        _ = sut.Build("crm");

        ReadGauge(metrics, "navision").Should().Be(DisMetrics.StateClosed);
        ReadGauge(metrics, "tomra").Should().Be(DisMetrics.StateClosed);
        ReadGauge(metrics, "zylinc").Should().Be(DisMetrics.StateClosed);
        ReadGauge(metrics, "crm").Should().Be(DisMetrics.StateClosed);
    }

    [Fact]
    public void Null_Upstream_Throws()
    {
        using var metrics = new DisMetrics();
        var sut = new DisResiliencePipelineFactory(
            metrics,
            NullLogger<DisResiliencePipelineFactory>.Instance);

        Action act = () => sut.Build(null!);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Legacy_Static_Build_Still_Returns_A_Pipeline()
    {
        // The test that existed before this refactor asserted DisResiliencePipeline.Build()
        // returned a non-null pipeline. Keep that contract intact.
        var pipeline = DisResiliencePipeline.Build();
        pipeline.Should().NotBeNull();
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static int ReadGauge(DisMetrics metrics, string upstream)
    {
        var observed = new Dictionary<string, int>(StringComparer.Ordinal);
        using var listener = new System.Diagnostics.Metrics.MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == DisMetrics.MeterName &&
                    instrument.Name == "dis_circuit_state")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<int>((_, v, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "upstream" && tag.Value is string s)
                {
                    observed[s] = v;
                }
            }
        });
        listener.Start();
        listener.RecordObservableInstruments();

        observed.TryGetValue(upstream, out var value);
        return value;
    }
}
