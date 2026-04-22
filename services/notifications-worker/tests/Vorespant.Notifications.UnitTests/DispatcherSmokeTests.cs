using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Common;
using Vorespant.Notifications.Worker.Channels;
using Vorespant.Notifications.Worker.Models;
using Vorespant.Notifications.Worker.Preferences;
using Vorespant.Notifications.Worker.Processing;
using Xunit;

namespace Vorespant.Notifications.UnitTests;

/// <summary>
/// Behavioural tests for <see cref="NotificationDispatcher"/>. Every test drives the dispatcher
/// through a mocked <see cref="INotificationPreferencesService"/> and fake
/// <see cref="INotificationChannel"/> instances — no SQL, no ACS, no FCM required.
/// </summary>
public sealed class DispatcherSmokeTests
{
    private static NotificationMessage Msg(
        string category = "alarmer",
        string severity = "warning",
        string contactId = "CON-1")
        => new(
            NotificationId: $"approval-events:MSG-1:{contactId}",
            ContactId: contactId,
            Category: category,
            Severity: severity,
            Title: "Hello",
            Body: "World",
            Data: null,
            QueuedAtUtc: DateTimeOffset.UtcNow);

    [Fact]
    public async Task All_enabled_channels_are_dispatched_to()
    {
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            PushEnabled = true,
            EmailEnabled = true,
            SmsEnabled = true,
        });
        var (push, email, sms) = (FakeChannel("push"), FakeChannel("email"), FakeChannel("sms"));

        var sut = new NotificationDispatcher(prefs, new[] { push, email, sms }, new SystemClock(), NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(), CancellationToken.None);

        outcomes.Should().HaveCount(3);
        outcomes.Should().OnlyContain(o => o.Sent);
        await prefs.Received(1).GetAsync("CON-1", "alarmer", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Category_disabled_drops_everything()
    {
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            CategoryEnabled = false,
            PushEnabled = true,
        });
        var sut = new NotificationDispatcher(prefs, new[] { FakeChannel("push") }, new SystemClock(), NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(category: "godkendelser"), CancellationToken.None);

        outcomes.Should().ContainSingle(o => !o.Sent && o.Reason == "category-disabled");
    }

    [Fact]
    public async Task Severity_below_floor_drops_everything()
    {
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            MinimumSeverity = "critical",
            PushEnabled = true,
        });
        var sut = new NotificationDispatcher(prefs, new[] { FakeChannel("push") }, new SystemClock(), NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(severity: "warning"), CancellationToken.None);

        outcomes.Should().ContainSingle(o => !o.Sent && o.Reason == "below-severity-floor");
    }

    [Fact]
    public async Task Quiet_hours_suppress_non_critical()
    {
        // 02:00 local — well inside a 22:00 → 07:00 window.
        var clock = Substitute.For<IClock>();
        clock.CopenhagenNow.Returns(new DateTime(2026, 04, 21, 02, 00, 00, DateTimeKind.Unspecified));
        clock.UtcNow.Returns(new DateTimeOffset(2026, 04, 21, 00, 00, 00, TimeSpan.Zero));

        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            PushEnabled = true,
            QuietHoursStart = TimeSpan.FromHours(22),
            QuietHoursEnd = TimeSpan.FromHours(7),
        });
        var sut = new NotificationDispatcher(prefs, new[] { FakeChannel("push") }, clock, NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(severity: "warning"), CancellationToken.None);

        outcomes.Should().ContainSingle(o => !o.Sent && o.Reason == "quiet-hours");
    }

    [Fact]
    public async Task Critical_pierces_quiet_hours()
    {
        var clock = Substitute.For<IClock>();
        clock.CopenhagenNow.Returns(new DateTime(2026, 04, 21, 02, 00, 00, DateTimeKind.Unspecified));
        clock.UtcNow.Returns(new DateTimeOffset(2026, 04, 21, 00, 00, 00, TimeSpan.Zero));

        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            PushEnabled = true,
            QuietHoursStart = TimeSpan.FromHours(22),
            QuietHoursEnd = TimeSpan.FromHours(7),
        });
        var sut = new NotificationDispatcher(prefs, new[] { FakeChannel("push") }, clock, NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(severity: "critical"), CancellationToken.None);

        outcomes.Should().ContainSingle(o => o.Sent && o.Channel == "push");
    }

    [Fact]
    public async Task Channel_opted_out_is_reported_not_sent()
    {
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            PushEnabled = true,
            EmailEnabled = false,
            SmsEnabled = false,
        });
        var sut = new NotificationDispatcher(
            prefs,
            new[] { FakeChannel("push"), FakeChannel("email"), FakeChannel("sms") },
            new SystemClock(),
            NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(), CancellationToken.None);

        outcomes.Should().HaveCount(3);
        outcomes.Should().Contain(o => o.Channel == "push"  && o.Sent);
        outcomes.Should().Contain(o => o.Channel == "email" && !o.Sent && o.Reason == "channel-opted-out");
        outcomes.Should().Contain(o => o.Channel == "sms"   && !o.Sent && o.Reason == "channel-opted-out");
    }

    [Fact]
    public async Task Channel_throwing_is_isolated_from_other_channels()
    {
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default with
        {
            PushEnabled = true,
            EmailEnabled = true,
            SmsEnabled = false,
        });
        var push = FakeChannel("push");
        var email = Substitute.For<INotificationChannel>();
        email.Name.Returns("email");
        email.SendAsync(Arg.Any<NotificationMessage>(), Arg.Any<CancellationToken>())
            .Returns<Task<ChannelOutcome>>(_ => throw new InvalidOperationException("boom"));

        var sut = new NotificationDispatcher(
            prefs,
            new[] { push, email },
            new SystemClock(),
            NullLogger<NotificationDispatcher>.Instance);

        var outcomes = await sut.DispatchAsync(Msg(), CancellationToken.None);

        outcomes.Should().Contain(o => o.Channel == "push"  && o.Sent);
        outcomes.Should().Contain(o => o.Channel == "email" && !o.Sent && o.Reason == "InvalidOperationException");
    }

    [Fact]
    public async Task Preference_category_comes_from_message_category()
    {
        // The dispatcher must pass msg.Category (the GAP-007 Danish string emitted by
        // EventFanOutService) straight to the preferences service — not translate it.
        var prefs = StubPrefs(NotificationPreferencesSnapshot.Default);
        var sut = new NotificationDispatcher(prefs, Array.Empty<INotificationChannel>(), new SystemClock(), NullLogger<NotificationDispatcher>.Instance);

        await sut.DispatchAsync(Msg(category: "rapporter"), CancellationToken.None);

        await prefs.Received(1).GetAsync("CON-1", "rapporter", Arg.Any<CancellationToken>());
    }

    private static INotificationPreferencesService StubPrefs(NotificationPreferencesSnapshot snapshot)
    {
        var prefs = Substitute.For<INotificationPreferencesService>();
        prefs.GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(snapshot);
        return prefs;
    }

    private static INotificationChannel FakeChannel(string name)
    {
        var ch = Substitute.For<INotificationChannel>();
        ch.Name.Returns(name);
        ch.SendAsync(Arg.Any<NotificationMessage>(), Arg.Any<CancellationToken>())
            .Returns(new ChannelOutcome(name, true));
        return ch;
    }
}
