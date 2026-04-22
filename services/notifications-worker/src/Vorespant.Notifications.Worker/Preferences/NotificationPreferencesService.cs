using Vorespant.Notifications.Worker.Inbox;

namespace Vorespant.Notifications.Worker.Preferences;

/// <summary>
/// Resolves a user's notification preferences for a specific category. The worker calls this
/// once per inbound <see cref="Vorespant.Notifications.Worker.Models.NotificationMessage"/> —
/// the return value drives channel selection, severity filtering, and quiet-hours suppression.
/// </summary>
/// <remarks>
/// Category strings are the GAP-007 Danish tokens (<c>alarmer</c>, <c>godkendelser</c>,
/// <c>afhentninger</c>, <c>service</c>, <c>personale</c>, <c>rapporter</c>). The worker emits
/// them from <see cref="NotificationCategoryMapExtensions.ToPreferenceCategory"/>.
/// When no row exists for the user+category the implementation returns a sensible default
/// (push + in-app on, email + SMS off, no quiet hours, info floor) so a brand-new user still
/// receives notifications.
/// </remarks>
public interface INotificationPreferencesService
{
    /// <summary>
    /// Loads the preference snapshot for <paramref name="userId"/> in the given
    /// <paramref name="preferenceCategory"/>.
    /// </summary>
    Task<NotificationPreferencesSnapshot> GetAsync(
        string userId,
        string preferenceCategory,
        CancellationToken ct = default);
}

/// <summary>
/// Preference snapshot for one (user, category) pair. Channel flags, severity floor, and quiet
/// hours are all resolved before the snapshot reaches <see cref="Processing.NotificationDispatcher"/>.
/// </summary>
/// <param name="CategoryEnabled">Master switch — when false every channel is suppressed regardless of the flags below.</param>
/// <param name="PushEnabled">Push (FCM) opt-in for this category.</param>
/// <param name="EmailEnabled">Email (ACS) opt-in for this category.</param>
/// <param name="SmsEnabled">SMS (ACS) opt-in for this category.</param>
/// <param name="MinimumSeverity">Severity floor: <c>info</c> | <c>warning</c> | <c>critical</c>. Events below the floor are dropped before channel dispatch.</param>
/// <param name="QuietHoursStart">Europe/Copenhagen time-of-day from which non-critical notifications are held.</param>
/// <param name="QuietHoursEnd">Europe/Copenhagen time-of-day at which delivery resumes. <c>null</c> only when <paramref name="QuietHoursStart"/> is also <c>null</c>.</param>
public sealed record NotificationPreferencesSnapshot(
    bool CategoryEnabled,
    bool PushEnabled,
    bool EmailEnabled,
    bool SmsEnabled,
    string MinimumSeverity,
    TimeSpan? QuietHoursStart,
    TimeSpan? QuietHoursEnd)
{
    /// <summary>
    /// Default preferences for a user who has never touched their notification settings:
    /// every category enabled, push only (email + SMS off), info floor, no quiet hours.
    /// </summary>
    public static NotificationPreferencesSnapshot Default { get; } = new(
        CategoryEnabled: true,
        PushEnabled: true,
        EmailEnabled: false,
        SmsEnabled: false,
        MinimumSeverity: "info",
        QuietHoursStart: null,
        QuietHoursEnd: null);
}

/// <summary>
/// Stub implementation used when SQL isn't wired up (local dev / unit tests without a DB).
/// Always returns <see cref="NotificationPreferencesSnapshot.Default"/> — every channel on,
/// no quiet hours. Do not use in production; the DI container swaps it for
/// <see cref="DapperNotificationPreferencesService"/> whenever SQL_CONNECTION is set.
/// </summary>
internal sealed class StubNotificationPreferencesService : INotificationPreferencesService
{
    /// <inheritdoc />
    public Task<NotificationPreferencesSnapshot> GetAsync(
        string userId, string preferenceCategory, CancellationToken ct = default)
        => Task.FromResult(NotificationPreferencesSnapshot.Default with
        {
            // Stub mode fires every channel so end-to-end smoke tests exercise all three.
            PushEnabled = true,
            EmailEnabled = true,
            SmsEnabled = true,
        });
}

/// <summary>
/// Maps the worker's internal <see cref="NotificationCategory"/> enum to the GAP-007 Danish
/// category string that keys <c>vp.NotificationPreferences</c>. The mapping is deliberately
/// coarser than the enum — several worker categories share a single user-facing pref bucket
/// (e.g. <see cref="NotificationCategory.RvmAlert"/> + <see cref="NotificationCategory.ServiceCase"/>
/// both sit under "alarmer" because the user's mental model is "RVM problemer").
/// </summary>
public static class NotificationCategoryMapExtensions
{
    /// <summary>
    /// Returns the GAP-007 preference-category string for the supplied enum value.
    /// </summary>
    /// <remarks>
    /// Keep this table in lockstep with <c>NotificationCategories</c> on the API side
    /// (<c>services/api/src/Vorespant.Application/Profile/Dtos/NotificationPreferenceDto.cs</c>).
    /// </remarks>
    public static string ToPreferenceCategory(this NotificationCategory category) => category switch
    {
        NotificationCategory.RvmAlert          => "alarmer",
        NotificationCategory.ServiceCase       => "alarmer",
        NotificationCategory.ApprovalDecision  => "godkendelser",
        NotificationCategory.ApprovalRaised    => "godkendelser",
        NotificationCategory.VisitUpdate       => "afhentninger",
        NotificationCategory.ContentRelease    => "rapporter",
        NotificationCategory.Announcement      => "service",
        NotificationCategory.SystemAlert       => "service",
        _                                      => "service",
    };
}
