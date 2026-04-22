using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Application.Visits.Ports;

namespace Vorespant.Application.Notifications.Commands;

/// <summary>
/// Applies a notification-preferences patch inside a SQL transaction. The port
/// used here is <see cref="IUserProfileRepository"/> — preferences live on the
/// same <c>vp.NotificationPreferences</c> table as the boot-time profile read,
/// so reusing the profile repository keeps SQL in one place.
/// </summary>
/// <remarks>
/// After the upsert the handler reads the full, padded set back so the client
/// receives the canonical state (covers GAP-007 categories the caller did not
/// change). Failing to read back would force the mobile/web app to merge
/// locally which is a known foot-gun.
/// </remarks>
public sealed class UpdatePreferencesCommandHandler
    : IRequestHandler<UpdatePreferencesCommand, IReadOnlyList<NotificationPreferenceDto>>
{
    private readonly IUserProfileRepository _profiles;
    private readonly IUnitOfWork _uow;
    private readonly IUserContext _user;
    private readonly ILogger<UpdatePreferencesCommandHandler> _log;

    public UpdatePreferencesCommandHandler(
        IUserProfileRepository profiles,
        IUnitOfWork uow,
        IUserContext user,
        ILogger<UpdatePreferencesCommandHandler> log)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<IReadOnlyList<NotificationPreferenceDto>> Handle(
        UpdatePreferencesCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        await _profiles.UpsertNotificationPreferencesAsync(
            _user.UserId, request.Preferences, scope.Connection, scope.Transaction, ct)
            .ConfigureAwait(false);

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Notification preferences updated for {UserId} — {Count} categories touched",
            _user.UserId, request.Preferences.Count);

        // Return the full padded set so the client has a single canonical view.
        var persisted = await _profiles.GetNotificationPreferencesAsync(_user.UserId, ct).ConfigureAwait(false);
        return Pad(persisted);
    }

    // Returns the concrete List<T> — CA1859 flags the interface return type
    // on this private static helper because the call site immediately passes
    // the result into a record constructor parameter, and exposing the
    // concrete list saves a virtual dispatch at no external cost.
    private static List<NotificationPreferenceDto> Pad(
        IReadOnlyList<NotificationPreferenceDto> persisted)
    {
        var byCategory = persisted.ToDictionary(p => p.Category, StringComparer.OrdinalIgnoreCase);
        var result = new List<NotificationPreferenceDto>(NotificationCategories.All.Count);
        foreach (var category in NotificationCategories.All)
        {
            result.Add(byCategory.TryGetValue(category, out var existing)
                ? existing
                : new NotificationPreferenceDto(
                    Category: category,
                    Enabled: true,
                    Channels: new[] { NotificationChannels.InApp },
                    MinimumSeverity: NotificationSeverities.Info,
                    QuietHoursStart: null,
                    QuietHoursEnd: null));
        }
        return result;
    }
}
