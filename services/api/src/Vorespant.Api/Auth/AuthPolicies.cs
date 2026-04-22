namespace Vorespant.Api.Auth;

/// <summary>
/// Short aliases for the authorization policy names defined in
/// <see cref="AuthRegistration"/>. Keeps endpoint declarations readable —
/// <c>AuthPolicies.RequireKobmandOrAbove</c> instead of
/// <c>AuthRegistration.RequireKobmandOrAbovePolicy</c>.
/// </summary>
public static class AuthPolicies
{
    /// <summary>DRS staff (KS or TSG) only.</summary>
    public const string RequireDrsStaff = AuthRegistration.RequireDrsStaffPolicy;

    /// <summary>Caller is bound to the target <c>storeId</c> route value.</summary>
    public const string RequireStore = AuthRegistration.RequireStorePolicy;

    /// <summary>Købmand or above (Kobmand / Distriktchef / Hovedkontor / DRS KS / DRS TSG).</summary>
    public const string RequireKobmandOrAbove = AuthRegistration.RequireKobmandOrAbovePolicy;
}
