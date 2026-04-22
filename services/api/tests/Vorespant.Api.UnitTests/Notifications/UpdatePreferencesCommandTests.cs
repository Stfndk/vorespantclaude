using System.Data;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Notifications.Commands;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Application.Visits.Ports;
using Xunit;

namespace Vorespant.Api.UnitTests.Notifications;

/// <summary>
/// Unit tests for <see cref="UpdatePreferencesCommandValidator"/> and
/// <see cref="UpdatePreferencesCommandHandler"/>. Covers the GAP-007 category
/// allow-list, the channel + severity guard rails, and the
/// read-back-padded-set behaviour of the handler.
/// </summary>
public class UpdatePreferencesCommandTests
{
    private const string UserId = "019db502-0000-0000-0000-000000000002";

    // ------------- Validator -------------

    [Fact]
    public void Validator_accepts_single_valid_entry()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Alarmer, NotificationSeverities.Warning,
                 new[] { NotificationChannels.InApp, NotificationChannels.Push }),
        });
        new UpdatePreferencesCommandValidator().TestValidate(cmd).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_rejects_unknown_category()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref("bananer", NotificationSeverities.Info, new[] { NotificationChannels.InApp }),
        });
        var result = new UpdatePreferencesCommandValidator().TestValidate(cmd);
        result.ShouldHaveValidationErrorFor("Preferences[0].Category");
    }

    [Fact]
    public void Validator_rejects_empty_channels()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Godkendelser, NotificationSeverities.Info, Array.Empty<string>()),
        });
        var result = new UpdatePreferencesCommandValidator().TestValidate(cmd);
        result.ShouldHaveValidationErrorFor("Preferences[0].Channels");
    }

    [Fact]
    public void Validator_rejects_unknown_channel()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Godkendelser, NotificationSeverities.Info,
                 new[] { NotificationChannels.InApp, "carrier-pigeon" }),
        });
        var result = new UpdatePreferencesCommandValidator().TestValidate(cmd);
        result.ShouldHaveValidationErrorFor("Preferences[0].Channels");
    }

    [Fact]
    public void Validator_rejects_unknown_severity()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Godkendelser, "kaboom", new[] { NotificationChannels.InApp }),
        });
        var result = new UpdatePreferencesCommandValidator().TestValidate(cmd);
        result.ShouldHaveValidationErrorFor("Preferences[0].MinimumSeverity");
    }

    [Fact]
    public void Validator_rejects_malformed_quiet_hours()
    {
        var cmd = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Godkendelser, NotificationSeverities.Info,
                 new[] { NotificationChannels.InApp },
                 quietStart: "22", quietEnd: "7:0"),
        });
        var result = new UpdatePreferencesCommandValidator().TestValidate(cmd);
        result.ShouldHaveValidationErrorFor("Preferences[0].QuietHoursStart");
        result.ShouldHaveValidationErrorFor("Preferences[0].QuietHoursEnd");
    }

    [Fact]
    public void Validator_rejects_empty_payload()
    {
        var cmd = new UpdatePreferencesCommand(Array.Empty<NotificationPreferenceDto>());
        new UpdatePreferencesCommandValidator().TestValidate(cmd)
            .ShouldHaveValidationErrorFor(c => c.Preferences);
    }

    // ------------- Handler -------------

    [Fact]
    public async Task Handler_commits_and_returns_padded_canonical_set()
    {
        var profiles = Substitute.For<IUserProfileRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var user = Substitute.For<IUserContext>();
        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);

        var scope = Substitute.For<IUnitOfWorkScope>();
        scope.Connection.Returns(Substitute.For<IDbConnection>());
        scope.Transaction.Returns(Substitute.For<IDbTransaction>());
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        // The repo read-back only returns one category; handler must pad the rest.
        profiles.GetNotificationPreferencesAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>(new[]
                {
                    Pref(NotificationCategories.Alarmer, NotificationSeverities.Critical,
                         new[] { NotificationChannels.Email }),
                }));

        var handler = new UpdatePreferencesCommandHandler(
            profiles, uow, user, NullLogger<UpdatePreferencesCommandHandler>.Instance);

        var patch = new UpdatePreferencesCommand(new[]
        {
            Pref(NotificationCategories.Alarmer, NotificationSeverities.Critical,
                 new[] { NotificationChannels.Email }),
        });

        var result = await handler.Handle(patch, CancellationToken.None);

        result.Should().HaveCount(NotificationCategories.All.Count);
        result.Select(p => p.Category).Should().BeEquivalentTo(NotificationCategories.All);
        result.Single(p => p.Category == NotificationCategories.Alarmer)
              .MinimumSeverity.Should().Be(NotificationSeverities.Critical);
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await profiles.Received(1).UpsertNotificationPreferencesAsync(
            UserId, patch.Preferences,
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
    }

    // ------------- Helper -------------

    private static NotificationPreferenceDto Pref(
        string category, string severity, IReadOnlyList<string> channels,
        string? quietStart = null, string? quietEnd = null) => new(
            Category: category,
            Enabled: true,
            Channels: channels,
            MinimumSeverity: severity,
            QuietHoursStart: quietStart,
            QuietHoursEnd: quietEnd);
}
