using Vorespant.Domain;

namespace Vorespant.Application.Ports;

/// <summary>
/// The authenticated caller's identity, flattened from the JWT for easy consumption
/// in handlers. Populated by the API layer's claims transformer at request start.
/// </summary>
/// <remarks>
/// Handlers must never reach into <see cref="System.Security.Claims.ClaimsPrincipal"/>
/// directly — they use <see cref="IUserContext"/> so the token shape is a single,
/// testable concern of the API layer.
/// </remarks>
public interface IUserContext
{
    /// <summary>Object id of the user (<c>oid</c> for Entra tokens, <c>sub</c> fallback).</summary>
    string UserId { get; }

    /// <summary>Display name from the <c>name</c> claim, or <c>null</c> if absent.</summary>
    string? DisplayName { get; }

    /// <summary>Primary role derived from the <c>persona</c> claim.</summary>
    VoresPantRole Role { get; }

    /// <summary>The raw persona claim string (lowercase) — kept for diagnostics.</summary>
    string Persona { get; }

    /// <summary>Store ids the caller is authorised to act on.</summary>
    IReadOnlyList<string> StoreIds { get; }

    /// <summary>Retail chain id for chain-scoped users (<c>Hovedkontor</c>).</summary>
    string? ChainId { get; }

    /// <summary><c>true</c> if the caller is a DRS workforce user (KS or TSG).</summary>
    bool IsDrsStaff { get; }

    /// <summary><c>true</c> when the request carried a valid JWT.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Convenience: returns <c>true</c> if the caller can act on <paramref name="storeId"/>.</summary>
    /// <param name="storeId">The store id the operation targets.</param>
    bool CanAccessStore(string storeId);
}
