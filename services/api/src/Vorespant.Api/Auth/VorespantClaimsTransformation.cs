using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Vorespant.Domain;

namespace Vorespant.Api.Auth;

/// <summary>
/// Normalises claims across the two JWT issuers (Entra External ID and DRS workforce)
/// onto the Vores Pant short names defined in <see cref="VorespantClaimTypes"/>.
/// </summary>
/// <remarks>
/// Why this exists: External ID emits custom attributes prefixed with
/// <c>extension_…</c>, while the DRS workforce tenant emits them as plain app-role
/// claims. Normalising at the boundary means handlers read one shape only.
/// Transformation is idempotent — re-running it on a principal that already has the
/// short claims is a no-op.
/// </remarks>
public sealed class VorespantClaimsTransformation : IClaimsTransformation
{
    /// <inheritdoc/>
    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity identity || !identity.IsAuthenticated)
        {
            return Task.FromResult(principal);
        }

        // Idempotency guard — don't re-emit claims we already added.
        if (identity.HasClaim(c => c.Type == VorespantClaimTypes.Persona))
        {
            return Task.FromResult(principal);
        }

        var personaRaw = ReadFirst(identity,
            VorespantClaimTypes.Persona,
            "extension_persona",
            "persona",
            ClaimTypes.Role);

        if (!string.IsNullOrWhiteSpace(personaRaw))
        {
            identity.AddClaim(new Claim(VorespantClaimTypes.Persona, personaRaw.ToLowerInvariant()));

            // Also add a ClaimTypes.Role so RequireRole policies work uniformly.
            if (RoleParser.TryFromClaim(personaRaw, out var role))
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));
            }
        }

        var userId = ReadFirst(identity, "oid", "sub", VorespantClaimTypes.UserId);
        if (!string.IsNullOrWhiteSpace(userId) && !identity.HasClaim(c => c.Type == VorespantClaimTypes.UserId))
        {
            identity.AddClaim(new Claim(VorespantClaimTypes.UserId, userId));
        }

        // Store ids: External ID uses extension_store_ids (semicolon-delimited CSV),
        // workforce uses multiple store_id claims. Fold both into repeated short claims.
        var storeIdsRaw = ReadFirst(identity, "extension_store_ids", "storeIds");
        if (!string.IsNullOrWhiteSpace(storeIdsRaw))
        {
            foreach (var id in storeIdsRaw.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!identity.HasClaim(c => c.Type == VorespantClaimTypes.StoreId && c.Value == id))
                {
                    identity.AddClaim(new Claim(VorespantClaimTypes.StoreId, id));
                }
            }
        }

        var chainId = ReadFirst(identity, "extension_chain_id", "chainId", VorespantClaimTypes.ChainId);
        if (!string.IsNullOrWhiteSpace(chainId) && !identity.HasClaim(c => c.Type == VorespantClaimTypes.ChainId))
        {
            identity.AddClaim(new Claim(VorespantClaimTypes.ChainId, chainId));
        }

        return Task.FromResult(principal);
    }

    /// <summary>Returns the first non-empty claim value across the supplied claim names.</summary>
    private static string? ReadFirst(ClaimsIdentity identity, params string[] names)
    {
        foreach (var name in names)
        {
            var value = identity.FindFirst(name)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }
        return null;
    }
}
