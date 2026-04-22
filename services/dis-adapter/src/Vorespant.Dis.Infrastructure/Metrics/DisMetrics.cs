using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace Vorespant.Dis.Infrastructure.Metrics;

/// <summary>
/// OpenTelemetry <see cref="Meter"/> + instruments for the DIS adapter. Exposes the
/// <c>dis_requests_total</c> counter, <c>dis_request_duration_ms</c> histogram, and
/// <c>dis_circuit_state</c> gauge that dashboards + alerts read.
/// </summary>
/// <remarks>
/// <para>
/// The meter name is <c>Vorespant.Dis</c> — must match the wildcard added by the
/// AddOpenTelemetry wiring in <see cref="Vorespant.Observability.TelemetryExtensions"/>.
/// Consumers register the class as a singleton and increment counters from the
/// Polly <c>OnOpened</c>/<c>OnClosed</c>/<c>OnHalfOpened</c> callbacks + the
/// authenticating message handler.
/// </para>
/// <para>
/// The circuit-state gauge uses the observable pattern: Polly updates the
/// <see cref="ConcurrentDictionary{TKey,TValue}"/> when a breaker transitions, and
/// the gauge callback snapshots the dictionary each time OTel samples it. This
/// keeps the Polly callbacks cheap (dictionary write) while giving analysts a
/// per-upstream breaker state with zero blocking calls from the exporter thread.
/// </para>
/// </remarks>
public sealed class DisMetrics : IDisposable
{
    /// <summary>Meter name — must be added to the OTel <c>AddMeter</c> wiring.</summary>
    public const string MeterName = "Vorespant.Dis";

    /// <summary>0 — closed (normal); 1 — half-open (probing); 2 — open (short-circuiting).</summary>
    public const int StateClosed = 0;
    public const int StateHalfOpen = 1;
    public const int StateOpen = 2;

    private readonly Meter _meter;
    private readonly Counter<long> _requestsTotal;
    private readonly Histogram<double> _requestDuration;
    private readonly ConcurrentDictionary<string, int> _circuitState = new();

    /// <summary>
    /// Constructs the meter and all instruments. Singleton lifetime — a second
    /// instantiation would create a duplicate meter and the exporter would double-count.
    /// </summary>
    public DisMetrics()
    {
        _meter = new Meter(MeterName, "1.0.0");

        _requestsTotal = _meter.CreateCounter<long>(
            name: "dis_requests_total",
            unit: "{requests}",
            description: "Count of outbound DIS requests, tagged with upstream + outcome.");

        _requestDuration = _meter.CreateHistogram<double>(
            name: "dis_request_duration_ms",
            unit: "ms",
            description: "Wall-clock duration of outbound DIS requests, tagged with upstream.");

        _meter.CreateObservableGauge<int>(
            name: "dis_circuit_state",
            observeValues: ObserveCircuitStates,
            unit: "{state}",
            description: "Polly circuit-breaker state per upstream (0=closed, 1=half-open, 2=open).");
    }

    /// <summary>
    /// Records a completed DIS call.
    /// </summary>
    /// <param name="upstream">Upstream tag — <c>navision</c>, <c>tomra</c>, <c>zylinc</c>, <c>crm</c>.</param>
    /// <param name="outcome"><c>success</c> / <c>failure</c> / <c>short_circuit</c> / <c>timeout</c>.</param>
    /// <param name="durationMs">Wall-clock duration in milliseconds.</param>
    public void RecordRequest(string upstream, string outcome, double durationMs)
    {
        var tags = new KeyValuePair<string, object?>[]
        {
            new("upstream", upstream),
            new("outcome", outcome),
        };
        _requestsTotal.Add(1, tags);
        _requestDuration.Record(durationMs, tags);
    }

    /// <summary>
    /// Sets the breaker state for an upstream. Called from the Polly
    /// <c>OnOpened</c>/<c>OnClosed</c>/<c>OnHalfOpened</c> callbacks in the
    /// resilience pipeline factory.
    /// </summary>
    public void SetCircuitState(string upstream, int state) =>
        _circuitState[upstream] = state;

    /// <summary>
    /// Exposes the dictionary snapshot used by the observable gauge. Called by
    /// OTel exporters on their sampling cadence; cheap enough to be called
    /// frequently because it only snapshots the current keys.
    /// </summary>
    private IEnumerable<Measurement<int>> ObserveCircuitStates()
    {
        foreach (var kvp in _circuitState)
        {
            yield return new Measurement<int>(
                kvp.Value,
                new KeyValuePair<string, object?>("upstream", kvp.Key));
        }
    }

    /// <inheritdoc />
    public void Dispose() => _meter.Dispose();
}
