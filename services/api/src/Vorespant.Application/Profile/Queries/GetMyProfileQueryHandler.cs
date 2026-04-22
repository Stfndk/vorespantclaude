using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Domain;

namespace Vorespant.Application.Profile.Queries;

/// <summary>
/// Handles <see cref="GetMyProfileQuery"/> — builds a single consolidated view of
/// the caller from the ambient <see cref="IUserContext"/> + persisted user row +
/// store memberships + notification preferences. Used by the mobile and web
/// clients on every login boot.
/// </summary>
/// <remarks>
/// <para>
/// On first contact (persisted row missing) the handler upserts a new
/// <c>vp.User</c> row seeded from the token — one round-trip, no explicit
/// "onboard" step. Subsequent calls are pure reads.
/// </para>
/// <para>
/// Notification preferences are padded with defaults for every category in
/// <see cref="NotificationCategories.All"/> — the UI expects the full set so
/// the settings screen can render each category without a null-check.
/// </para>
/// </remarks>
public sealed class GetMyProfileQueryHandler : IRequestHandler<GetMyProfileQuery, UserProfileDto>
{
    private readonly IUserProfileRepository _profiles;
    private readonly IUserContext _user;
    private readonly ILogger<GetMyProfileQueryHandler> _log;

    public GetMyProfileQueryHandler(
        IUserProfileRepository profiles,
        IUserContext user,
        ILogger<GetMyProfileQueryHandler> log)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<UserProfileDto> Handle(GetMyProfileQuery request, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            // Middleware should reject before we get here, but the extra guard
            // is trivial and turns a NullRef into a clean 401 on the exotic
            // misconfiguration path.
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var row = await _profiles.GetAsync(_user.UserId, ct).ConfigureAwait(false);

        if (row is null)
        {
            _log.LogInformation("Seeding first-login user row for {UserId}", _user.UserId);
            await _profiles.UpsertFromTokenAsync(
                _user.UserId,
                _user.DisplayName ?? _user.UserId,
                email: string.Empty, // Email claim handled at the API boundary.
                persona: _user.Persona,
                ct).ConfigureAwait(false);

            row = await _profiles.GetAsync(_user.UserId, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("User row vanished after upsert.");
        }

        // DRS staff get the wildcard — repository returns every assigned store.
        var accessibleForFilter = _user.IsDrsStaff ? null : (IReadOnlyList<string>)_user.StoreIds.ToList();

        var stores = await _profiles.GetStoresAsync(_user.UserId, accessibleForFilter, ct).ConfigureAwait(false);
        var prefs = await _profiles.GetNotificationPreferencesAsync(_user.UserId, ct).ConfigureAwait(false);

        return new UserProfileDto(
            UserId: row.UserId,
            DisplayName: row.DisplayName,
            Email: row.Email,
            PreferredLocale: row.PreferredLocale,
            Role: _user.Role,
            Persona: _user.Persona,
            IsDrsStaff: _user.IsDrsStaff,
            Stores: stores,
            ChainId: _user.ChainId,
            NotificationPreferences: PadMissingCategories(prefs));
    }

    /// <summary>
    /// Ensures every <see cref="NotificationCategories.All"/> entry is represented.
    /// Categories without a persisted preference are defaulted to "enabled, in-app
    /// only, min severity info" — the safest all-on starting position.
    /// </summary>
    /// <remarks>
    /// Returns <see cref="List{T}"/> rather than <see cref="IReadOnlyList{T}"/>
    /// — the caller records the result as the positional constructor argument
    /// of <c>ProfileDto.NotificationPreferences</c>, and CA1859 flags the
    /// private helper because returning the interface forces a virtual call on
    /// every subsequent enumeration. The method is <c>private static</c>; no
    /// outside caller observes the change.
    /// </remarks>
    private static List<NotificationPreferenceDto> PadMissingCategories(
        IReadOnlyList<NotificationPreferenceDto> persisted)
    {
        var byCategory = persisted.ToDictionary(p => p.Category, StringComparer.OrdinalIgnoreCase);
        var padded = new List<NotificationPreferenceDto>(NotificationCategories.All.Count);
        foreach (var category in NotificationCategories.All)
        {
            padded.Add(byCategory.TryGetValue(category, out var existing)
                ? existing
                : Default(category));
        }
        return padded;
    }

    private static NotificationPreferenceDto Default(string category) => new(
        Category: category,
        Enabled: true,
        Channels: new[] { NotificationChannels.InApp },
        MinimumSeverity: NotificationSeverities.Info,
        QuietHoursStart: null,
        QuietHoursEnd: null);
}
