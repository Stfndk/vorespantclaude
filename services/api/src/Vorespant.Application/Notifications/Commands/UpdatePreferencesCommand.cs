using MediatR;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Notifications.Commands;

/// <summary>
/// Replace the caller's notification preferences for the supplied categories.
/// Categories not present in <paramref name="Preferences"/> are left alone so
/// the client can send a partial update (e.g. only "alarmer" when the user
/// changes one toggle in the settings screen).
/// </summary>
public sealed record UpdatePreferencesCommand(
    IReadOnlyList<NotificationPreferenceDto> Preferences) : IRequest<IReadOnlyList<NotificationPreferenceDto>>;
