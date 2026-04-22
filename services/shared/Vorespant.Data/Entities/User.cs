namespace Vorespant.Data.Entities;

/// <summary>
/// An authenticated Vores Pant principal — store staff, DRS internal users,
/// and drivers. Mirrors the <c>vp.[User]</c> table.
/// </summary>
/// <remarks>
/// Users are keyed externally by their Entra object id (<see cref="EntraObjectId"/>);
/// the local <see cref="DataEntity.Id"/> is used by application tables to keep
/// FK overhead consistent with the NEWSEQUENTIALID/BIGINT pattern.
/// </remarks>
public sealed record User : DataEntity
{
    /// <summary>Entra ID object id — the primary lookup key on sign-in.</summary>
    public Guid EntraObjectId { get; init; }

    /// <summary>Canonical email address.</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>Display name as supplied by Entra.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>ISO 639-1 language tag (e.g. "da", "en"). Defaults to "da".</summary>
    public string LanguageTag { get; init; } = "da";

    /// <summary>
    /// Primary store for store-scoped users. <see langword="null"/> for DRS
    /// internal roles which don't belong to a single store.
    /// </summary>
    public Guid? PrimaryStoreId { get; init; }

    /// <summary>Last successful sign-in (UTC).</summary>
    public DateTimeOffset? LastLoginAt { get; init; }

    /// <summary>
    /// When <see langword="false"/>, all tokens are rejected regardless of
    /// Entra state. Used for emergency revocation.
    /// </summary>
    public bool IsActive { get; init; } = true;
}
