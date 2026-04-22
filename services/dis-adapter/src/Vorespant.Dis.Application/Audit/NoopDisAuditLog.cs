using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Vorespant.Dis.Application.Audit;

/// <summary>
/// No-op <see cref="IDisAuditLog"/> used when SQL-backed audit storage is not configured
/// (local development without a database, stub mode, unit-test composition roots).
/// </summary>
/// <remarks>
/// Emits a single debug-level log line per entry so that developers running the adapter locally
/// still get a visible trail of DIS calls without the SQL dependency. Keeping the no-op in the
/// Application layer means <c>DependencyInjection</c> can fall back to it without dragging
/// <c>Vorespant.Data</c> into composition when SQL is absent.
/// </remarks>
public sealed class NoopDisAuditLog : IDisAuditLog
{
    private readonly ILogger<NoopDisAuditLog> _logger;

    /// <summary>
    /// Creates a no-op audit log writer.
    /// </summary>
    /// <param name="logger">Used for the single debug-level trace line per call.</param>
    public NoopDisAuditLog(ILogger<NoopDisAuditLog> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    [SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates",
        Justification = "No-op dev-fallback writer used only when SQL audit is not configured. " +
                        "The SQL-backed IDisAuditLog is the hot path; refactoring this single " +
                        "debug line to a LoggerMessage source generator adds boilerplate without " +
                        "a meaningful perf benefit.")]
    public Task RecordAsync(DisAuditEntry entry, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // Debug level — not info — so it never clutters staging / prod logs if someone
        // forgets to wire the SQL writer.
        _logger.LogDebug(
            "DIS audit (noop): correlation={CorrelationId} upstream={Upstream} op={Operation} status={StatusCode} duration={DurationMs}ms",
            entry.CorrelationId,
            entry.Upstream,
            entry.Operation,
            entry.StatusCode,
            (long)entry.Duration.TotalMilliseconds);

        return Task.CompletedTask;
    }
}
