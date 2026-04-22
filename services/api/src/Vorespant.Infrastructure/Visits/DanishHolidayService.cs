using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Visits.Ports;

namespace Vorespant.Infrastructure.Visits;

/// <summary>
/// In-memory Danish holiday calendar. Uses the computus algorithm for the
/// Easter-dependent holidays and a static list for the fixed-date ones. Results
/// are cached in <see cref="IMemoryCache"/> by year so a hot validator doesn't
/// recompute 8 times per request.
/// </summary>
/// <remarks>
/// <para>
/// We deliberately avoid an external holiday API here — the set of Danish
/// public holidays is fixed by law and rarely changes (last change was
/// Store Bededag's removal, effective 2024-01-01). Hard-coding is simpler and
/// removes a runtime dependency from the critical path of CreateVisit.
/// </para>
/// <para>
/// A business day is Monday–Friday (weekday 1–5 in
/// <see cref="DayOfWeek"/> terms) AND not a public holiday.
/// </para>
/// </remarks>
public sealed class DanishHolidayService : IDanishHolidayService
{
    private readonly IMemoryCache _cache;
    private readonly ILogger<DanishHolidayService> _log;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);

    public DanishHolidayService(IMemoryCache cache, ILogger<DanishHolidayService> log)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <inheritdoc />
    public Task<bool> IsHolidayAsync(DateOnly localDate, CancellationToken ct = default)
    {
        var set = _cache.GetOrCreate($"vp:dk-holidays:{localDate.Year}", entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTtl;
            _log.LogDebug("Building Danish holiday set for year {Year}", localDate.Year);
            return ComputeHolidays(localDate.Year);
        })!;
        return Task.FromResult(set.Contains(localDate));
    }

    /// <inheritdoc />
    public async Task<bool> IsBusinessDayAsync(DateOnly localDate, CancellationToken ct = default)
    {
        var dow = localDate.DayOfWeek;
        if (dow is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        return !await IsHolidayAsync(localDate, ct).ConfigureAwait(false);
    }

    /// <summary>Full set of Danish public holidays for a calendar year.</summary>
    private static HashSet<DateOnly> ComputeHolidays(int year)
    {
        var easter = ComputeEasterSunday(year);
        var holidays = new HashSet<DateOnly>
        {
            new(year, 1, 1),                         // Nytårsdag
            easter.AddDays(-3),                      // Skærtorsdag
            easter.AddDays(-2),                      // Langfredag
            easter,                                  // Påskedag
            easter.AddDays(1),                       // Anden påskedag
            easter.AddDays(39),                      // Kristi himmelfartsdag
            easter.AddDays(49),                      // Pinsedag
            easter.AddDays(50),                      // Anden pinsedag
            new(year, 12, 24),                       // Juleaftensdag (bank holiday in practice)
            new(year, 12, 25),                       // Juledag
            new(year, 12, 26),                       // Anden juledag
            new(year, 12, 31),                       // Nytårsaftensdag (bank holiday in practice)
        };
        // Grundlovsdag (5 June) is a half-day — treated as a business day for
        // scheduling purposes. Store Bededag removed effective 2024.
        return holidays;
    }

    /// <summary>Anonymous-Gregorian (Meeus/Jones/Butcher) computus for Easter Sunday.</summary>
    private static DateOnly ComputeEasterSunday(int year)
    {
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = (19 * a + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + 2 * e + 2 * i - h - k) % 7;
        var m = (a + 11 * h + 22 * l) / 451;
        var month = (h + l - 7 * m + 114) / 31;
        var day = ((h + l - 7 * m + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }
}
