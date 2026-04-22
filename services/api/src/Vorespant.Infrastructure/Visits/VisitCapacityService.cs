using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Application.Visits.Ports;
using DataVisitRepository = Vorespant.Data.Repositories.VisitRepository;

namespace Vorespant.Infrastructure.Visits;

/// <summary>Options controlling the per-store daily visit cap.</summary>
public sealed class VisitCapacityOptions
{
    /// <summary>
    /// Maximum live (non-cancelled) visits a single store may hold on one day.
    /// Today a flat number — per-store overrides arrive with COMP-008 when the
    /// scheduler takes ownership of capacity planning.
    /// </summary>
    public int DefaultDailyCap { get; init; } = 2;
}

/// <summary>
/// Naïve capacity service — consults the visit count on the requested day and
/// returns whether another booking fits under the daily cap. Good enough for
/// the GAP-002 auto-approve rule until COMP-008 ships per-driver routing.
/// </summary>
public sealed class VisitCapacityService : IVisitCapacityService
{
    private readonly DataVisitRepository _visits;
    private readonly VisitCapacityOptions _options;
    private readonly ILogger<VisitCapacityService> _log;

    public VisitCapacityService(
        DataVisitRepository visits,
        IOptions<VisitCapacityOptions> options,
        ILogger<VisitCapacityService> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <inheritdoc />
    public async Task<bool> HasCapacityAsync(
        Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default)
    {
        var count = await _visits.CountForStoreOnDayAsync(storeId, dayStartUtc, ct).ConfigureAwait(false);
        var hasCap = count < _options.DefaultDailyCap;
        _log.LogDebug(
            "Capacity probe: store {StoreId} day {DayStart:yyyy-MM-dd} → {Count}/{Cap} ({Result})",
            storeId, dayStartUtc, count, _options.DefaultDailyCap, hasCap ? "OK" : "FULL");
        return hasCap;
    }
}
