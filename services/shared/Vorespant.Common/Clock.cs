namespace Vorespant.Common;

/// <summary>
/// Abstraction over the system clock. Storage is UTC; display + business-rule evaluation is Europe/Copenhagen.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
    DateTimeOffset CopenhagenNow { get; }
    TimeZoneInfo CopenhagenTz { get; }
}

public sealed class SystemClock : IClock
{
    public TimeZoneInfo CopenhagenTz { get; } = TryLoadCopenhagen();

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public DateTimeOffset CopenhagenNow => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, CopenhagenTz);

    private static TimeZoneInfo TryLoadCopenhagen()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");
        }
        catch (TimeZoneNotFoundException)
        {
            // Windows fallback
            return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        }
    }
}
