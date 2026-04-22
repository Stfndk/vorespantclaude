namespace Vorespant.Domain;

/// <summary>
/// The seven roles recognised by the Vores Pant API. Five are store personas
/// (Entra External ID tenant) and two are DRS workforce roles (corporate Entra).
/// </summary>
/// <remarks>
/// The enum values double as the canonical claim string when lowercased —
/// <see cref="RoleParser.TryFromClaim(string?, out VoresPantRole)"/> maps claim
/// values to enum members. The claim values are defined in <see cref="Personas"/>.
/// </remarks>
public enum VoresPantRole
{
    /// <summary>Not yet resolved (default).</summary>
    Unknown = 0,

    /// <summary>Flaskedreng — floor staff at a store.</summary>
    Flaskedreng,

    /// <summary>Souschef — assistant manager.</summary>
    Souschef,

    /// <summary>Købmand — store owner.</summary>
    Kobmand,

    /// <summary>Distriktchef — regional manager across multiple stores.</summary>
    Distriktchef,

    /// <summary>Hovedkontor — chain head-office role.</summary>
    Hovedkontor,

    /// <summary>DRS KS — customer service / back office.</summary>
    DrsKs,

    /// <summary>DRS TSG — technical service group.</summary>
    DrsTsg,
}

/// <summary>
/// Parses the string persona claim values emitted by Entra External ID and the DRS
/// workforce tenant into the typed <see cref="VoresPantRole"/> enum.
/// </summary>
public static class RoleParser
{
    /// <summary>
    /// Attempts to convert a persona claim value to a <see cref="VoresPantRole"/>.
    /// </summary>
    /// <param name="claimValue">The <c>persona</c> claim value (case-insensitive).</param>
    /// <param name="role">The resolved role, or <see cref="VoresPantRole.Unknown"/> if no match.</param>
    /// <returns><c>true</c> when the claim mapped to a known role; otherwise <c>false</c>.</returns>
    public static bool TryFromClaim(string? claimValue, out VoresPantRole role)
    {
        role = (claimValue ?? string.Empty).ToLowerInvariant() switch
        {
            Personas.Flaskedreng => VoresPantRole.Flaskedreng,
            Personas.Souschef => VoresPantRole.Souschef,
            Personas.Kobmand => VoresPantRole.Kobmand,
            Personas.Distriktchef => VoresPantRole.Distriktchef,
            Personas.Hovedkontor => VoresPantRole.Hovedkontor,
            Personas.DrsKs => VoresPantRole.DrsKs,
            Personas.DrsTsg => VoresPantRole.DrsTsg,
            _ => VoresPantRole.Unknown,
        };
        return role != VoresPantRole.Unknown;
    }

    /// <summary>Returns <c>true</c> if the role is one of the two DRS workforce roles.</summary>
    public static bool IsDrsStaff(this VoresPantRole role) =>
        role is VoresPantRole.DrsKs or VoresPantRole.DrsTsg;

    /// <summary>Returns <c>true</c> if the role is <c>Købmand</c> or a superior store role.</summary>
    public static bool IsKobmandOrAbove(this VoresPantRole role) =>
        role is VoresPantRole.Kobmand or VoresPantRole.Distriktchef or VoresPantRole.Hovedkontor;
}
