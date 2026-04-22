using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Data;
using Vorespant.Notifications.Worker.Preferences;
using Xunit;

namespace Vorespant.Notifications.UnitTests.Preferences;

/// <summary>
/// Exercises the JSON-blob parsing path of <see cref="DapperNotificationPreferencesService"/>
/// via its internal <c>ParseRow</c> method — no SQL connection needed. Data-driven tests cover
/// the five fallback scenarios the worker documentation lists:
/// valid JSON → strongly-typed snapshot, malformed JSON → defaults, half-configured quiet
/// hours → ignored, null-settings → defaults, legacy severity strings → normalised.
/// </summary>
public sealed class DapperNotificationPreferencesServiceTests
{
    private static DapperNotificationPreferencesService Sut()
        => new(Substitute.For<ISqlConnectionFactory>(),
               NullLogger<DapperNotificationPreferencesService>.Instance);

    [Fact]
    public void ParseRow_happy_path_maps_channels_and_quiet_hours()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = "warning",
            Settings = @"{ ""channels"": [""push"", ""email""], ""quietHoursStart"": ""22:00"", ""quietHoursEnd"": ""07:00"" }",
        };

        var snapshot = Sut().ParseRow(row, "U-1", "alarmer");

        snapshot.CategoryEnabled.Should().BeTrue();
        snapshot.PushEnabled.Should().BeTrue();
        snapshot.EmailEnabled.Should().BeTrue();
        snapshot.SmsEnabled.Should().BeFalse();
        snapshot.MinimumSeverity.Should().Be("warning");
        snapshot.QuietHoursStart.Should().Be(TimeSpan.FromHours(22));
        snapshot.QuietHoursEnd.Should().Be(TimeSpan.FromHours(7));
    }

    [Fact]
    public void ParseRow_channel_names_are_case_insensitive()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = "info",
            Settings = @"{ ""channels"": [""PUSH"", ""Sms""] }",
        };

        var snapshot = Sut().ParseRow(row, "U-2", "godkendelser");

        snapshot.PushEnabled.Should().BeTrue();
        snapshot.SmsEnabled.Should().BeTrue();
        snapshot.EmailEnabled.Should().BeFalse();
    }

    [Fact]
    public void ParseRow_malformed_json_falls_back_to_defaults_but_preserves_enabled_and_severity()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = "critical",
            Settings = @"{ this is not valid json ...",
        };

        var snapshot = Sut().ParseRow(row, "U-3", "alarmer");

        // The invalid blob is logged and ignored — channel flags fall back to "all off".
        snapshot.CategoryEnabled.Should().BeTrue();
        snapshot.PushEnabled.Should().BeFalse();
        snapshot.EmailEnabled.Should().BeFalse();
        snapshot.SmsEnabled.Should().BeFalse();
        // But the severity floor from the well-formed columns is still honoured.
        snapshot.MinimumSeverity.Should().Be("critical");
    }

    [Fact]
    public void ParseRow_null_settings_leaves_quiet_hours_null_and_channels_empty()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = "info",
            Settings = null,
        };

        var snapshot = Sut().ParseRow(row, "U-4", "rapporter");

        snapshot.PushEnabled.Should().BeFalse();
        snapshot.EmailEnabled.Should().BeFalse();
        snapshot.SmsEnabled.Should().BeFalse();
        snapshot.QuietHoursStart.Should().BeNull();
        snapshot.QuietHoursEnd.Should().BeNull();
    }

    [Fact]
    public void ParseRow_half_configured_quiet_hours_are_ignored()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = "info",
            Settings = @"{ ""channels"": [""push""], ""quietHoursStart"": ""22:00"" }", // no end
        };

        var snapshot = Sut().ParseRow(row, "U-5", "service");

        snapshot.QuietHoursStart.Should().BeNull();
        snapshot.QuietHoursEnd.Should().BeNull();
        snapshot.PushEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData("warning",   "warning")]
    [InlineData("critical",  "critical")]
    [InlineData("info",      "info")]
    [InlineData("INFO",      "info")]
    [InlineData("  Warning ", "warning")]
    [InlineData("nonsense",  "info")]   // unknown → info floor (fail-open)
    [InlineData(null,        "info")]
    public void ParseRow_normalises_severity_strings(string? raw, string expected)
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = true,
            MinimumSeverity = raw,
            Settings = null,
        };

        var snapshot = Sut().ParseRow(row, "U-6", "alarmer");

        snapshot.MinimumSeverity.Should().Be(expected);
    }

    [Fact]
    public void ParseRow_category_disabled_row_returns_disabled_snapshot()
    {
        var row = new DapperNotificationPreferencesService.PrefRow
        {
            Enabled = false,
            MinimumSeverity = "info",
            Settings = @"{ ""channels"": [""push""] }",
        };

        var snapshot = Sut().ParseRow(row, "U-7", "afhentninger");

        snapshot.CategoryEnabled.Should().BeFalse();
        // Channel flags still reflect the row so a later "re-enable" is a single-field flip.
        snapshot.PushEnabled.Should().BeTrue();
    }

    [Theory]
    [InlineData("22:00",  22, 0)]
    [InlineData("7:00",    7, 0)]
    [InlineData("07:00",   7, 0)]
    [InlineData("23:30",  23, 30)]
    public void ParseTimeOfDay_accepts_common_hh_mm_strings(string input, int hours, int minutes)
    {
        DapperNotificationPreferencesService.ParseTimeOfDay(input)
            .Should().Be(new TimeSpan(hours, minutes, 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("25:00")]     // impossible hour
    [InlineData("nonsense")]
    [InlineData("22")]        // missing minutes
    public void ParseTimeOfDay_returns_null_for_invalid_inputs(string? input)
    {
        DapperNotificationPreferencesService.ParseTimeOfDay(input).Should().BeNull();
    }
}
