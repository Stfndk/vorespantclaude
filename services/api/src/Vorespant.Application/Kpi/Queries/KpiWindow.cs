namespace Vorespant.Application.Kpi.Queries;

/// <summary>
/// Shared window-bounds validator used by every KPI query so the 400 messaging
/// is consistent. Throws <see cref="ArgumentException"/>; callers let it
/// bubble to the middleware which maps to 400 <c>validation_error</c>.
/// </summary>
internal static class KpiWindow
{
    /// <summary>Validates <paramref name="from"/> &lt;= <paramref name="to"/> and the span &lt;= <paramref name="maxWindowDays"/>.</summary>
    /// <param name="from">Inclusive start.</param>
    /// <param name="to">Inclusive end.</param>
    /// <param name="maxWindowDays">Maximum allowed span.</param>
    /// <exception cref="ArgumentException">When the range is invalid.</exception>
    public static void Validate(DateOnly from, DateOnly to, int maxWindowDays)
    {
        if (to < from)
        {
            throw new ArgumentException(
                $"'to' ({to:yyyy-MM-dd}) must not be earlier than 'from' ({from:yyyy-MM-dd}).",
                nameof(to));
        }

        var days = to.DayNumber - from.DayNumber + 1;
        if (days > maxWindowDays)
        {
            throw new ArgumentException(
                $"Window of {days} days exceeds the maximum of {maxWindowDays}.",
                nameof(to));
        }
    }
}
