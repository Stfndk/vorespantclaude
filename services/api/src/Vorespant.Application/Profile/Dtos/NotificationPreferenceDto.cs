namespace Vorespant.Application.Profile.Dtos;

/// <summary>
/// Per-category notification preference — the GAP-007 shape. Each category in
/// <see cref="NotificationCategories"/> has exactly one row per user. The user
/// chooses (a) whether the category is on at all, (b) which channels fire,
/// (c) minimum severity, and (d) optional quiet hours.
/// </summary>
/// <param name="Category">One of the GAP-007 categories — <c>alarmer</c>, <c>godkendelser</c>, <c>afhentninger</c>, <c>service</c>, <c>personale</c>, <c>rapporter</c>.</param>
/// <param name="Enabled">Master switch — when false, no channel fires regardless of the individual flags below.</param>
/// <param name="Channels">Which delivery channels are active for this category. <c>inapp</c> is always on when <paramref name="Enabled"/> is true; <c>email</c>, <c>sms</c>, and <c>push</c> are opt-in.</param>
/// <param name="MinimumSeverity">Minimum severity that produces a notification — <c>info</c> | <c>warning</c> | <c>critical</c>. Events below this floor are silently dropped before the worker reaches the channel selector.</param>
/// <param name="QuietHoursStart">Europe/Copenhagen 24h time (<c>HH:mm</c>) from which non-critical notifications are held. Null = always on.</param>
/// <param name="QuietHoursEnd">Europe/Copenhagen 24h time at which delivery resumes. Null when <paramref name="QuietHoursStart"/> is null. A null end with a non-null start is rejected by the validator.</param>
public sealed record NotificationPreferenceDto(
    string Category,
    bool Enabled,
    IReadOnlyList<string> Channels,
    string MinimumSeverity,
    string? QuietHoursStart,
    string? QuietHoursEnd);

/// <summary>
/// Canonical GAP-007 notification categories. The notifications-worker
/// (COMP-008) keys off these exact strings — do not rename without updating
/// the worker and the mobile/web UI catalogues in lockstep.
/// </summary>
public static class NotificationCategories
{
    public const string Alarmer = "alarmer";
    public const string Godkendelser = "godkendelser";
    public const string Afhentninger = "afhentninger";
    public const string Service = "service";
    public const string Personale = "personale";
    public const string Rapporter = "rapporter";

    /// <summary>Full set, iteration order matches the GAP-007 table.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Alarmer, Godkendelser, Afhentninger, Service, Personale, Rapporter,
    ];

    /// <summary>Returns true if the supplied value is one of the canonical categories.</summary>
    public static bool IsKnown(string? value) =>
        value is not null && All.Contains(value, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Canonical notification channels. Matches the column names the
/// notifications-worker publishes on.
/// </summary>
public static class NotificationChannels
{
    public const string InApp = "inapp";
    public const string Email = "email";
    public const string Sms = "sms";
    public const string Push = "push";

    public static readonly IReadOnlyList<string> All = [InApp, Email, Sms, Push];

    public static bool IsKnown(string? value) =>
        value is not null && All.Contains(value, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Canonical severity floor strings.</summary>
public static class NotificationSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static readonly IReadOnlyList<string> All = [Info, Warning, Critical];

    public static bool IsKnown(string? value) =>
        value is not null && All.Contains(value, StringComparer.OrdinalIgnoreCase);
}
