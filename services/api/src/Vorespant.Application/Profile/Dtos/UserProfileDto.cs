using Vorespant.Domain;

namespace Vorespant.Application.Profile.Dtos;

/// <summary>
/// The authenticated caller's own profile — identity, persona, the stores they
/// can act on, and their current notification preferences. Backs <c>GET /api/v1/profile/me</c>
/// (journey JRN-006) and is the single endpoint the mobile/web clients hit on
/// boot to render the top-bar avatar + navigation guards.
/// </summary>
/// <param name="UserId">Stable identity id — Entra <c>oid</c>.</param>
/// <param name="DisplayName">Best-effort display name sourced from Entra <c>name</c> claim and overridable by the user via <c>PATCH /me</c>.</param>
/// <param name="Email">Primary email, mirrored from Entra. Read-only on this endpoint — changes flow through Entra's profile-edit flow.</param>
/// <param name="PreferredLocale">BCP-47 tag (e.g. <c>da-DK</c>, <c>en-GB</c>). Drives i18n on web + mobile.</param>
/// <param name="Role">Flattened from the persona claim (see <see cref="VoresPantRole"/>).</param>
/// <param name="Persona">Raw persona string — kept for diagnostics and matches the JWT claim.</param>
/// <param name="IsDrsStaff">Convenience flag — true when Role is DrsKs or DrsTsg.</param>
/// <param name="Stores">The stores the caller is allowed to act on. Always concrete ids; DRS staff receive an empty list here (wildcard is implied by <paramref name="IsDrsStaff"/>).</param>
/// <param name="ChainId">Chain scope for Hovedkontor users; null otherwise.</param>
/// <param name="NotificationPreferences">Current per-category notification preferences. Upserted via <c>PUT /api/v1/notifications/preferences</c>.</param>
public sealed record UserProfileDto(
    string UserId,
    string DisplayName,
    string Email,
    string PreferredLocale,
    VoresPantRole Role,
    string Persona,
    bool IsDrsStaff,
    IReadOnlyList<UserStoreDto> Stores,
    string? ChainId,
    IReadOnlyList<NotificationPreferenceDto> NotificationPreferences);

/// <summary>
/// One store the caller belongs to. The API never returns full store objects on
/// the profile endpoint — only the minimal set the UI needs for the store switcher.
/// </summary>
/// <param name="StoreId">Store id (Guid as string to match the identity-token shape).</param>
/// <param name="Name">Human-readable name used in the switcher list.</param>
/// <param name="ChainId">The store's retail chain id — used by the UI to bucket the switcher.</param>
/// <param name="IsDefault">True for the user's preferred default store. Exactly one store is the default at any time.</param>
public sealed record UserStoreDto(
    string StoreId,
    string Name,
    string ChainId,
    bool IsDefault);
