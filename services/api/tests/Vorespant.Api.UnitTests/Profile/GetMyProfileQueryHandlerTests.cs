using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Application.Profile.Queries;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Profile;

/// <summary>
/// Unit tests for <see cref="GetMyProfileQueryHandler"/> — covers the first-login
/// upsert path, the DRS wildcard vs store-persona filter split, and the default
/// notification-preference padding for missing GAP-007 categories.
/// </summary>
public class GetMyProfileQueryHandlerTests
{
    private const string UserId = "019db501-0000-0000-0000-000000000001";
    private const string DisplayName = "Test User";
    private const string Persona = "kobmand";

    [Fact]
    public async Task Handle_seeds_user_row_on_first_login_then_re_reads()
    {
        var (handler, profiles, _) = Build(isDrsStaff: false, storeIds: new[] { "S-1" });

        // First call returns null (new user), second returns the seeded row.
        profiles.GetAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(
                    Task.FromResult<UserProfileRow?>(null),
                    Task.FromResult<UserProfileRow?>(Row()));
        profiles.GetStoresAsync(UserId, Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<UserStoreDto>>(Array.Empty<UserStoreDto>()));
        profiles.GetNotificationPreferencesAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>(Array.Empty<NotificationPreferenceDto>()));

        var dto = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        dto.UserId.Should().Be(UserId);
        dto.DisplayName.Should().Be(DisplayName);
        await profiles.Received(1).UpsertFromTokenAsync(
            UserId, DisplayName, string.Empty, Persona, Arg.Any<CancellationToken>());
        await profiles.Received(2).GetAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_for_store_persona_passes_token_store_ids_as_filter()
    {
        var tokenStores = new[] { "S-10", "S-11" };
        var (handler, profiles, _) = Build(isDrsStaff: false, storeIds: tokenStores);

        profiles.GetAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<UserProfileRow?>(Row()));
        profiles.GetStoresAsync(UserId, Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<UserStoreDto>>(Array.Empty<UserStoreDto>()));
        profiles.GetNotificationPreferencesAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>(Array.Empty<NotificationPreferenceDto>()));

        await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        await profiles.Received(1).GetStoresAsync(
            UserId,
            Arg.Is<IReadOnlyList<string>?>(list => list != null && list.SequenceEqual(tokenStores)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_for_DRS_staff_passes_null_filter_for_wildcard_access()
    {
        var (handler, profiles, _) = Build(isDrsStaff: true, storeIds: Array.Empty<string>());

        profiles.GetAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<UserProfileRow?>(Row()));
        profiles.GetStoresAsync(UserId, Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<UserStoreDto>>(Array.Empty<UserStoreDto>()));
        profiles.GetNotificationPreferencesAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>(Array.Empty<NotificationPreferenceDto>()));

        var dto = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        dto.IsDrsStaff.Should().BeTrue();
        await profiles.Received(1).GetStoresAsync(
            UserId,
            Arg.Is<IReadOnlyList<string>?>(list => list == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_pads_missing_notification_categories_with_defaults()
    {
        var (handler, profiles, _) = Build(isDrsStaff: false, storeIds: new[] { "S-1" });

        // Persist only one category — the others must be padded.
        var onlyAlarmer = new NotificationPreferenceDto(
            Category: NotificationCategories.Alarmer,
            Enabled: false,
            Channels: new[] { NotificationChannels.Email },
            MinimumSeverity: NotificationSeverities.Critical,
            QuietHoursStart: "22:00",
            QuietHoursEnd: "07:00");

        profiles.GetAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<UserProfileRow?>(Row()));
        profiles.GetStoresAsync(UserId, Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<UserStoreDto>>(Array.Empty<UserStoreDto>()));
        profiles.GetNotificationPreferencesAsync(UserId, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>(new[] { onlyAlarmer }));

        var dto = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        dto.NotificationPreferences.Should().HaveCount(NotificationCategories.All.Count);
        dto.NotificationPreferences.Select(p => p.Category)
           .Should().BeEquivalentTo(NotificationCategories.All);

        // The persisted "alarmer" row came through untouched.
        var alarmer = dto.NotificationPreferences.Single(p => p.Category == NotificationCategories.Alarmer);
        alarmer.Enabled.Should().BeFalse();
        alarmer.MinimumSeverity.Should().Be(NotificationSeverities.Critical);

        // Every other category should be padded with the default shape.
        var defaults = dto.NotificationPreferences.Where(p => p.Category != NotificationCategories.Alarmer);
        defaults.Should().OnlyContain(p =>
            p.Enabled
            && p.Channels.Count == 1
            && p.Channels[0] == NotificationChannels.InApp
            && p.MinimumSeverity == NotificationSeverities.Info
            && p.QuietHoursStart == null
            && p.QuietHoursEnd == null);
    }

    [Fact]
    public async Task Handle_throws_UnauthorizedAccessException_when_caller_not_authenticated()
    {
        var (handler, _, user) = Build(isDrsStaff: false, storeIds: Array.Empty<string>());
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(new GetMyProfileQuery(), CancellationToken.None);
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    // ------------------------------------------------------------------

    private static UserProfileRow Row() => new(
        UserId: UserId,
        DisplayName: DisplayName,
        Email: "user@example.com",
        PreferredLocale: "da-DK",
        DefaultStoreId: null,
        LastSeenUtc: new DateTimeOffset(2026, 04, 21, 12, 00, 00, TimeSpan.Zero));

    private static (GetMyProfileQueryHandler handler, IUserProfileRepository profiles, IUserContext user)
        Build(bool isDrsStaff, IReadOnlyList<string> storeIds)
    {
        var profiles = Substitute.For<IUserProfileRepository>();
        var user = Substitute.For<IUserContext>();

        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);
        user.DisplayName.Returns(DisplayName);
        user.Role.Returns(isDrsStaff ? VoresPantRole.DrsKs : VoresPantRole.Kobmand);
        user.Persona.Returns(Persona);
        user.StoreIds.Returns(storeIds);
        user.ChainId.Returns((string?)null);
        user.IsDrsStaff.Returns(isDrsStaff);

        var handler = new GetMyProfileQueryHandler(profiles, user, NullLogger<GetMyProfileQueryHandler>.Instance);
        return (handler, profiles, user);
    }
}
