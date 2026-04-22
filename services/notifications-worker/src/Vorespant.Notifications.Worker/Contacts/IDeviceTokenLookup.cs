namespace Vorespant.Notifications.Worker.Contacts;

/// <summary>
/// Fetches the list of <strong>active</strong> FCM device tokens registered for a user. A user
/// may have zero or more tokens — one per device they've signed in on — so the return is a
/// collection. The caller is responsible for fanning out a push send to each token and for
/// pruning tokens that FCM reports as invalid.
/// </summary>
/// <remarks>
/// Active = <c>RevokedUtc IS NULL</c>. Tokens the mobile app has unregistered (e.g. the user
/// signed out or wiped the app) carry a non-null <c>RevokedUtc</c> and are filtered out at the
/// SQL layer.
/// </remarks>
public interface IDeviceTokenLookup
{
    /// <summary>
    /// Returns every active FCM device token for <paramref name="userId"/>, newest first.
    /// </summary>
    /// <returns>
    /// Empty collection when the user has no registered devices — the caller treats that as
    /// "push not reachable" rather than an error. Never <c>null</c>.
    /// </returns>
    Task<IReadOnlyList<DeviceToken>> GetActiveTokensAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Marks a token as revoked. Called from <c>FcmPushSender</c> when FCM returns
    /// <c>registration-token-not-registered</c> or <c>invalid-argument</c> — we soft-delete the
    /// row so the next push doesn't try to reuse it.
    /// </summary>
    Task RevokeTokenAsync(Guid tokenId, CancellationToken ct = default);
}

/// <summary>Raw projection of a single active <c>vp.DeviceToken</c> row.</summary>
/// <param name="Id">Surrogate key — used when revoking a token after a failed send.</param>
/// <param name="Token">The opaque FCM registration string. Treat as a secret in logs — never log verbatim.</param>
/// <param name="Platform"><c>ios</c> or <c>android</c>. Informational only — FCM abstracts the platform.</param>
public sealed record DeviceToken(Guid Id, string Token, string Platform);
