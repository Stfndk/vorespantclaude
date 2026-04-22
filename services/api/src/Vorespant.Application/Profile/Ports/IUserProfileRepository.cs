using System.Data;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Profile.Ports;

/// <summary>
/// Application-layer port over the user-profile persistence surface —
/// <c>vp.User</c>, <c>vp.UserStore</c>, <c>vp.Store</c>, and
/// <c>vp.NotificationPreferences</c>. Every method is token-scoped by the
/// handler before it's reached; repositories never consult
/// <see cref="Vorespant.Application.Ports.IUserContext"/> themselves.
/// </summary>
public interface IUserProfileRepository
{
    /// <summary>
    /// Load the persistent half of the caller's profile — the bits that live in
    /// our SQL, not in the Entra token. Returns <c>null</c> when the user has a
    /// valid token but no matching row; the handler upserts on first contact.
    /// </summary>
    /// <param name="userId">Entra object id.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<UserProfileRow?> GetAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Insert a freshly-seen user record — called once on first login. Idempotent
    /// on a unique-key collision (race-safe under concurrent sign-ins from two
    /// devices).
    /// </summary>
    Task UpsertFromTokenAsync(
        string userId,
        string displayName,
        string email,
        string persona,
        CancellationToken ct = default);

    /// <summary>
    /// Update the user's editable fields — display name, preferred locale,
    /// default store. Throws <see cref="KeyNotFoundException"/> when the user
    /// row is missing.
    /// </summary>
    Task UpdateEditableFieldsAsync(
        string userId,
        string? displayName,
        string? preferredLocale,
        string? defaultStoreId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);

    /// <summary>
    /// Load the stores the user belongs to, intersected with the supplied set
    /// of accessible store ids (from the token). The handler passes the
    /// authoritative list so the repository never second-guesses the token.
    /// DRS staff pass <c>null</c> to skip the filter and see every assigned store.
    /// </summary>
    /// <param name="userId">Entra object id.</param>
    /// <param name="accessibleStoreIds">Token-derived allow-list, or <c>null</c> for DRS wildcard.</param>
    Task<IReadOnlyList<UserStoreDto>> GetStoresAsync(
        string userId,
        IReadOnlyList<string>? accessibleStoreIds,
        CancellationToken ct = default);

    /// <summary>
    /// Load the user's full notification-preferences table — one row per
    /// <see cref="NotificationCategories"/> entry. When no row exists for a
    /// category the handler fills in the defaults before returning.
    /// </summary>
    Task<IReadOnlyList<NotificationPreferenceDto>> GetNotificationPreferencesAsync(
        string userId,
        CancellationToken ct = default);

    /// <summary>
    /// Upsert the supplied preference rows. Missing categories are left alone —
    /// the caller is expected to pass the full set that a PUT request replaces.
    /// </summary>
    Task UpsertNotificationPreferencesAsync(
        string userId,
        IReadOnlyList<NotificationPreferenceDto> preferences,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);
}

/// <summary>
/// Flat projection of the <c>vp.User</c> row. Kept in the port surface so we can
/// keep the Domain layer free of persistence-aware types.
/// </summary>
/// <param name="UserId">Entra object id.</param>
/// <param name="DisplayName">User-editable display name — falls back to the token's <c>name</c> claim when null.</param>
/// <param name="Email">Primary email, mirrored from Entra at first login.</param>
/// <param name="PreferredLocale">BCP-47 tag; <c>da-DK</c> default.</param>
/// <param name="DefaultStoreId">Preferred default store id (null until the user picks one).</param>
/// <param name="LastSeenUtc">Sliding "last login" timestamp — maintained by the API on each request.</param>
public sealed record UserProfileRow(
    string UserId,
    string DisplayName,
    string Email,
    string PreferredLocale,
    string? DefaultStoreId,
    DateTimeOffset LastSeenUtc);
