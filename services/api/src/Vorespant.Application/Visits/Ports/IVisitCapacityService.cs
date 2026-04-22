namespace Vorespant.Application.Visits.Ports;

/// <summary>
/// Answers "does this store still have room on this day?" during the
/// GAP-002 auto-approve evaluation. Implementation consults the repository
/// (same-day count) against a per-store daily cap.
/// </summary>
public interface IVisitCapacityService
{
    /// <summary>
    /// Check whether a new pickup can be scheduled on the given day for the
    /// given store without blowing capacity.
    /// </summary>
    /// <param name="storeId">Target store.</param>
    /// <param name="dayStartUtc">Midnight (UTC) of the calendar day under evaluation.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>true</c> when a new visit would leave at least one slot remaining.
    /// <c>false</c> when the store is at or above its daily cap.
    /// </returns>
    Task<bool> HasCapacityAsync(Guid storeId, DateTimeOffset dayStartUtc, CancellationToken ct = default);
}
