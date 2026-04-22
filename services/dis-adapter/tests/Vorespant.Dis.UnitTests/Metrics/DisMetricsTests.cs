using System.Diagnostics.Metrics;
using FluentAssertions;
using Vorespant.Dis.Infrastructure.Metrics;
using Xunit;

namespace Vorespant.Dis.UnitTests.Metrics;

/// <summary>
/// Verifies the counter, histogram, and observable gauge emit the expected values +
/// tag dimensions. Uses a <see cref="MeterListener"/> so tests don't depend on an
/// OTel exporter being wired.
/// </summary>
public sealed class DisMetricsTests
{
    [Fact]
    public void RecordRequest_Increments_Counter_With_Upstream_And_Outcome_Tags()
    {
        using var metrics = new DisMetrics();
        var observed = new List<(string instrument, long value, IReadOnlyDictionary<string, object?> tags)>();

        using var listener = CreateListenerFor(metrics.GetType(), observed);

        metrics.RecordRequest("navision", "success", durationMs: 12.5);
        metrics.RecordRequest("navision", "failure", durationMs: 240.0);
        metrics.RecordRequest("tomra", "success", durationMs: 8.0);

        var counterEvents = observed
            .Where(e => e.instrument == "dis_requests_total")
            .ToList();

        counterEvents.Should().HaveCount(3);
        counterEvents.Should().ContainSingle(e =>
            e.value == 1 &&
            (string)e.tags["upstream"]! == "navision" &&
            (string)e.tags["outcome"]! == "success");
        counterEvents.Should().ContainSingle(e =>
            (string)e.tags["upstream"]! == "navision" &&
            (string)e.tags["outcome"]! == "failure");
        counterEvents.Should().ContainSingle(e =>
            (string)e.tags["upstream"]! == "tomra");
    }

    [Fact]
    public void RecordRequest_Emits_Duration_Histogram()
    {
        using var metrics = new DisMetrics();
        var observed = new List<(string instrument, double value, IReadOnlyDictionary<string, object?> tags)>();

        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == DisMetrics.MeterName)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>((inst, v, tags, _) =>
        {
            var map = tags.ToArray().ToDictionary(kv => kv.Key, kv => kv.Value);
            observed.Add((inst.Name, v, map));
        });
        listener.Start();

        metrics.RecordRequest("zylinc", "success", durationMs: 77.3);

        observed.Should().ContainSingle(e =>
            e.instrument == "dis_request_duration_ms" &&
            Math.Abs(e.value - 77.3) < 0.0001 &&
            (string)e.tags["upstream"]! == "zylinc");
    }

    [Fact]
    public void SetCircuitState_Populates_Gauge_For_Each_Upstream()
    {
        using var metrics = new DisMetrics();
        metrics.SetCircuitState("navision", DisMetrics.StateOpen);
        metrics.SetCircuitState("tomra", DisMetrics.StateHalfOpen);
        metrics.SetCircuitState("crm", DisMetrics.StateClosed);

        var observations = new List<(int value, IReadOnlyDictionary<string, object?> tags)>();
        using var listener = new MeterListener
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
            var map = tags.ToArray().ToDictionary(kv => kv.Key, kv => kv.Value);
            observations.Add((v, map));
        });
        listener.Start();

        // RecordObservableInstruments triggers the gauge callback — simulates an
        // OTel exporter sample.
        listener.RecordObservableInstruments();

        observations.Should().HaveCount(3);
        observations.Should().ContainSingle(o => (string)o.tags["upstream"]! == "navision" && o.value == DisMetrics.StateOpen);
        observations.Should().ContainSingle(o => (string)o.tags["upstream"]! == "tomra" && o.value == DisMetrics.StateHalfOpen);
        observations.Should().ContainSingle(o => (string)o.tags["upstream"]! == "crm" && o.value == DisMetrics.StateClosed);
    }

    [Fact]
    public void State_Constants_Match_Dashboard_Contract()
    {
        // Dashboards + alerts read the numeric value directly; the contract is
        // 0=closed / 1=half-open / 2=open. If these drift, every ops workbook breaks.
        DisMetrics.StateClosed.Should().Be(0);
        DisMetrics.StateHalfOpen.Should().Be(1);
        DisMetrics.StateOpen.Should().Be(2);
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static MeterListener CreateListenerFor(
        Type _,
        List<(string instrument, long value, IReadOnlyDictionary<string, object?> tags)> sink)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == DisMetrics.MeterName)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((inst, v, tags, _) =>
        {
            var map = tags.ToArray().ToDictionary(kv => kv.Key, kv => kv.Value);
            sink.Add((inst.Name, v, map));
        });
        listener.Start();
        return listener;
    }
}
