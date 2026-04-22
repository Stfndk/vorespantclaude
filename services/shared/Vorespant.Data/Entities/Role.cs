namespace Vorespant.Data.Entities;

/// <summary>
/// A named application role (e.g. <c>store-admin</c>, <c>drs-driver</c>).
/// Mirrors the <c>vp.Role</c> table seeded by V0002.
/// </summary>
/// <remarks>
/// The <see cref="Code"/> values are cross-cutting contracts — renaming one
/// requires coordinated changes in the API role middleware, mobile/web
/// authorization, Container Apps env vars, and the seed migration.
/// </remarks>
public sealed record Role : DataEntity
{
    /// <summary>Canonical role identifier, e.g. <c>store-admin</c>.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Human-readable label shown in admin UIs.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Longer description of the role's scope.</summary>
    public string? Description { get; init; }
}
