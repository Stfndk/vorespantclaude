namespace Vorespant.Api.Auth;

/// <summary>
/// Custom claim names used by Vores Pant. External ID and workforce tokens use
/// different claim URIs, so the claims transformer normalises everything onto these
/// short names before handlers or policies read them.
/// </summary>
public static class VorespantClaimTypes
{
    /// <summary>The resolved persona string (e.g. <c>flaskedreng</c>, <c>drs_ks</c>).</summary>
    public const string Persona = "persona";

    /// <summary>A store id the user is allowed to act on. Appears multiple times for multi-store users.</summary>
    public const string StoreId = "store_id";

    /// <summary>The retail chain id for chain-scoped users.</summary>
    public const string ChainId = "chain_id";

    /// <summary>The Entra object id (<c>oid</c>) or <c>sub</c> fallback.</summary>
    public const string UserId = "user_id";
}
