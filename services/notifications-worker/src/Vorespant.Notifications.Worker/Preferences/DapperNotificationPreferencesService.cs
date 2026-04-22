using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data;

namespace Vorespant.Notifications.Worker.Preferences;

/// <summary>
/// SQL Server adapter for <see cref="INotificationPreferencesService"/>. Reads one row from
/// <c>vp.NotificationPreferences</c> keyed on <c>(UserId, Category)</c> and parses the JSON
/// <c>Settings</c> blob into a strongly-typed <see cref="NotificationPreferencesSnapshot"/>.
/// </summary>
/// <remarks>
/// When no row is found — or when the JSON blob is malformed — the service returns
/// <see cref="NotificationPreferencesSnapshot.Default"/>. A malformed JSON blob is logged at
/// warning level with the user id and category so ops can trace the bad row, but the user still
/// receives the notification (fail-open). This is deliberately lenient: we would rather deliver
/// a notification with best-effort defaults than drop it because a legacy row got corrupted.
/// </remarks>
public sealed class DapperNotificationPreferencesService : INotificationPreferencesService
{
    private const string LookupSql = @"
SELECT TOP 1 Enabled, MinimumSeverity, Settings
FROM vp.NotificationPreferences
WHERE UserId = @UserId AND Category = @Category;";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly ISqlConnectionFactory _sqlFactory;
    private readonly ILogger<DapperNotificationPreferencesService> _logger;

    /// <summary>
    /// Creates a new resolver bound to the supplied SQL connection factory.
    /// </summary>
    public DapperNotificationPreferencesService(
        ISqlConnectionFactory sqlFactory,
        ILogger<DapperNotificationPreferencesService> logger)
    {
        _sqlFactory = sqlFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<NotificationPreferencesSnapshot> GetAsync(
        string userId, string preferenceCategory, CancellationToken ct = default)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<PrefRow>(
            new CommandDefinition(LookupSql, new { UserId = userId, Category = preferenceCategory },
                cancellationToken: ct)).ConfigureAwait(false);

        if (row is null)
        {
            _logger.LogDebug(
                "No preferences row for {UserId}/{Category} — falling back to defaults.",
                userId, preferenceCategory);
            return NotificationPreferencesSnapshot.Default;
        }

        return ParseRow(row, userId, preferenceCategory);
    }

    /// <summary>
    /// Parses one raw preferences row into a snapshot. Pure function — factored out so unit tests
    /// can exercise the JSON handling without a SQL connection.
    /// </summary>
    public NotificationPreferencesSnapshot ParseRow(PrefRow row, string userIdForLog, string categoryForLog)
    {
        var channels = Array.Empty<string>();
        TimeSpan? quietStart = null;
        TimeSpan? quietEnd = null;

        if (!string.IsNullOrWhiteSpace(row.Settings))
        {
            try
            {
                var settings = JsonSerializer.Deserialize<SettingsBlob>(row.Settings!, JsonOpts);
                if (settings is not null)
                {
                    channels = settings.Channels ?? Array.Empty<string>();
                    quietStart = ParseTimeOfDay(settings.QuietHoursStart);
                    quietEnd = ParseTimeOfDay(settings.QuietHoursEnd);
                    if (quietStart is null ^ quietEnd is null)
                    {
                        _logger.LogWarning(
                            "Preferences row for {UserId}/{Category} has half-configured quiet hours; ignoring.",
                            userIdForLog, categoryForLog);
                        quietStart = null;
                        quietEnd = null;
                    }
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex,
                    "Preferences Settings JSON for {UserId}/{Category} is invalid — falling back to defaults for channels/quiet hours.",
                    userIdForLog, categoryForLog);
            }
        }

        return new NotificationPreferencesSnapshot(
            CategoryEnabled: row.Enabled,
            PushEnabled: ContainsIgnoreCase(channels, "push"),
            EmailEnabled: ContainsIgnoreCase(channels, "email"),
            SmsEnabled: ContainsIgnoreCase(channels, "sms"),
            MinimumSeverity: NormaliseSeverity(row.MinimumSeverity),
            QuietHoursStart: quietStart,
            QuietHoursEnd: quietEnd);
    }

    private static bool ContainsIgnoreCase(IReadOnlyCollection<string> set, string value)
        => set.Any(s => string.Equals(s, value, StringComparison.OrdinalIgnoreCase));

    private static string NormaliseSeverity(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "warning"  => "warning",
        "critical" => "critical",
        _          => "info",
    };

    /// <summary>
    /// Parses a <c>HH:mm</c> string into a <see cref="TimeSpan"/>. Returns null for nulls / blanks
    /// / malformed values. Permissive on purpose — we never want a bad preference row to block
    /// notification delivery.
    /// </summary>
    public static TimeSpan? ParseTimeOfDay(string? hhmm)
    {
        if (string.IsNullOrWhiteSpace(hhmm)) return null;
        return TimeSpan.TryParseExact(hhmm.Trim(), @"h\:mm", System.Globalization.CultureInfo.InvariantCulture, out var ts)
            ? ts
            : TimeSpan.TryParseExact(hhmm.Trim(), @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out ts)
                ? ts
                : null;
    }

    /// <summary>Raw projection of the three columns Dapper fetches.</summary>
    public sealed class PrefRow
    {
        public bool Enabled { get; init; }
        public string? MinimumSeverity { get; init; }
        public string? Settings { get; init; }
    }

    private sealed class SettingsBlob
    {
        public string[]? Channels { get; init; }
        public string? QuietHoursStart { get; init; }
        public string? QuietHoursEnd { get; init; }
    }
}
