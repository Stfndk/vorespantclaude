namespace Vorespant.Application.Visits.Ports;

/// <summary>
/// Resolves Danish public-holiday dates. Used by the visit create/reschedule
/// validator to reject requests that land on a non-business day.
/// </summary>
/// <remarks>
/// Implementations cache aggressively (24h TTL is fine — holidays are known
/// months in advance and the set doesn't change intra-year). The MVP
/// implementation hard-codes the calendar; a future pass may swap in the
/// nationalholidays.dk API.
/// </remarks>
public interface IDanishHolidayService
{
    /// <summary>
    /// Returns <c>true</c> if the supplied date is a Danish public holiday.
    /// The time component is ignored — only the Europe/Copenhagen calendar date matters.
    /// </summary>
    /// <param name="localDate">The calendar date in Europe/Copenhagen time.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<bool> IsHolidayAsync(DateOnly localDate, CancellationToken ct = default);

    /// <summary>
    /// Returns <c>true</c> if the date is a normal business day — i.e. not a
    /// weekend AND not a public holiday.
    /// </summary>
    Task<bool> IsBusinessDayAsync(DateOnly localDate, CancellationToken ct = default);
}
