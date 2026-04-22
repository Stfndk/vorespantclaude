using Microsoft.Extensions.Logging;
using Vorespant.Common;
using Vorespant.Notifications.Worker.Channels;
using Vorespant.Notifications.Worker.Models;
using Vorespant.Notifications.Worker.Preferences;

namespace Vorespant.Notifications.Worker.Processing;

/// <summary>
/// Fans a single <see cref="NotificationMessage"/> out to every channel the user opts into for
/// the notification's category, applying the severity floor and quiet-hours rules from the
/// user's <see cref="NotificationPreferencesSnapshot"/>.
/// </summary>
/// <remarks>
/// The contract with <see cref="EventFanOutService"/>: <see cref="NotificationMessage.Category"/>
/// is the GAP-007 Danish preference-category (<c>alarmer</c> | <c>godkendelser</c> |
/// <c>afhentninger</c> | <c>service</c> | <c>personale</c> | <c>rapporter</c>) — not the worker's
/// internal enum name. We pass it straight through to
/// <see cref="INotificationPreferencesService.GetAsync(string,string,CancellationToken)"/>.
///
/// Suppression rules (first match wins):
/// <list type="number">
///   <item><description><c>CategoryEnabled=false</c> → drop everything (user muted this category entirely).</description></item>
///   <item><description>Severity below <c>MinimumSeverity</c> → drop everything.</description></item>
///   <item><description>Quiet hours active and severity is not <c>critical</c> → drop everything.</description></item>
///   <item><description>Otherwise iterate <c>push</c> / <c>email</c> / <c>sms</c> and send to each whose channel-opt-in is true.</description></item>
/// </list>
/// A critical notification always pierces quiet hours — this is intentional (P1 RVM alarms
/// and service-case escalations must reach the user regardless of the time of day).
/// </remarks>
public sealed class NotificationDispatcher
{
    // Concrete Dictionary types for both lookups — CA1859 flags the interface
    // here because TryGetValue is called on a per-message hot path and interface
    // dispatch adds overhead vs the struct enumerator on Dictionary<TKey,TValue>.
    // Both fields are private and read-only, so exposing the concrete type has
    // no downside.
    private static readonly Dictionary<string, int> SeverityOrder =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["info"]     = 0,
            ["warning"]  = 1,
            ["critical"] = 2,
        };

    private readonly INotificationPreferencesService _preferences;
    private readonly Dictionary<string, INotificationChannel> _channels;
    private readonly IClock _clock;
    private readonly ILogger<NotificationDispatcher> _logger;

    /// <summary>
    /// Creates a new dispatcher. Every channel registered in DI is exposed via
    /// <paramref name="channels"/> and routed by <see cref="INotificationChannel.Name"/>.
    /// </summary>
    public NotificationDispatcher(
        INotificationPreferencesService preferences,
        IEnumerable<INotificationChannel> channels,
        IClock clock,
        ILogger<NotificationDispatcher> logger)
    {
        _preferences = preferences;
        _channels = channels.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Applies preference filtering and dispatches to every enabled channel.
    /// </summary>
    /// <returns>
    /// One <see cref="ChannelOutcome"/> per attempted channel (or a single synthetic outcome
    /// describing why the whole message was suppressed).
    /// </returns>
    public async Task<IReadOnlyList<ChannelOutcome>> DispatchAsync(NotificationMessage msg, CancellationToken ct)
    {
        var prefs = await _preferences.GetAsync(msg.ContactId, msg.Category, ct).ConfigureAwait(false);

        if (!prefs.CategoryEnabled)
        {
            _logger.LogInformation(
                "Category {Category} disabled for {ContactId} — skipping all channels.",
                msg.Category, msg.ContactId);
            return new[] { new ChannelOutcome("(all)", Sent: false, Reason: "category-disabled") };
        }

        if (!MeetsSeverityFloor(msg.Severity, prefs.MinimumSeverity))
        {
            _logger.LogInformation(
                "Severity {Severity} below floor {Floor} for {ContactId}/{Category} — dropping.",
                msg.Severity, prefs.MinimumSeverity, msg.ContactId, msg.Category);
            return new[] { new ChannelOutcome("(all)", Sent: false, Reason: "below-severity-floor") };
        }

        // Critical notifications pierce quiet hours on purpose — GAP-007 requires P1 alarms to
        // be delivered immediately regardless of the user's quiet-hours window.
        if (IsQuiet(prefs) && !IsCritical(msg.Severity))
        {
            _logger.LogInformation(
                "Quiet hours active for {ContactId} — suppressing non-critical {Category}.",
                msg.ContactId, msg.Category);
            return new[] { new ChannelOutcome("(all)", Sent: false, Reason: "quiet-hours") };
        }

        var outcomes = new List<ChannelOutcome>();
        foreach (var (name, enabled) in EnabledChannels(prefs))
        {
            if (!enabled)
            {
                outcomes.Add(new ChannelOutcome(name, Sent: false, Reason: "channel-opted-out"));
                continue;
            }

            if (!_channels.TryGetValue(name, out var ch))
            {
                // This happens when a channel sender is conditionally excluded from DI — log
                // once at Information so the operator can see what wasn't wired up.
                _logger.LogInformation("Channel {Channel} not registered in DI — skipping.", name);
                outcomes.Add(new ChannelOutcome(name, Sent: false, Reason: "channel-not-registered"));
                continue;
            }

            try
            {
                outcomes.Add(await ch.SendAsync(msg, ct).ConfigureAwait(false));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Channel {Channel} threw for {ContactId}", name, msg.ContactId);
                outcomes.Add(new ChannelOutcome(name, Sent: false, Reason: ex.GetType().Name));
            }
        }
        return outcomes;
    }

    /// <summary>
    /// Returns <c>true</c> when <paramref name="messageSeverity"/> is at or above
    /// <paramref name="floor"/>. Unknown strings are treated as <c>info</c> on purpose — we
    /// never want a typo in a preference row to silently drop notifications.
    /// </summary>
    private static bool MeetsSeverityFloor(string messageSeverity, string floor)
    {
        var msgRank = SeverityOrder.TryGetValue(messageSeverity, out var m) ? m : 0;
        var floorRank = SeverityOrder.TryGetValue(floor, out var f) ? f : 0;
        return msgRank >= floorRank;
    }

    private static bool IsCritical(string severity)
        => string.Equals(severity, "critical", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Evaluates the quiet-hours window in Europe/Copenhagen local time. Windows that cross
    /// midnight (e.g. 22:00 → 07:00) are supported via the two-branch comparison.
    /// </summary>
    private bool IsQuiet(NotificationPreferencesSnapshot prefs)
    {
        if (prefs.QuietHoursStart is null || prefs.QuietHoursEnd is null) return false;
        var now = _clock.CopenhagenNow.TimeOfDay;
        var start = prefs.QuietHoursStart.Value;
        var end = prefs.QuietHoursEnd.Value;
        return start <= end ? (now >= start && now < end) : (now >= start || now < end);
    }

    private static IEnumerable<(string Name, bool Enabled)> EnabledChannels(NotificationPreferencesSnapshot prefs)
    {
        yield return ("push",  prefs.PushEnabled);
        yield return ("email", prefs.EmailEnabled);
        yield return ("sms",   prefs.SmsEnabled);
    }
}
