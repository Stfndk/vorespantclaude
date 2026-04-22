using Microsoft.AspNetCore.Authorization;
using Vorespant.Domain;

namespace Vorespant.Api.Auth.Policies;

/// <summary>
/// Authorization requirement that the caller is bound to a specific <c>storeId</c>
/// (either via their <c>store_id</c> claims or because they are DRS staff).
/// </summary>
/// <remarks>
/// <para>
/// Use this via the <c>RequireStore</c> policy, which expects the target store id
/// as a route value named <c>storeId</c> — the handler then reads the current
/// HTTP context and checks membership in <c>IUserContext.StoreIds</c>.
/// </para>
/// <para>
/// DRS staff bypass the check because they must be able to act on any store; their
/// access boundary is the DRS workforce tenant, not per-store claims.
/// </para>
/// </remarks>
public sealed class StoreAccessRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Evaluates <see cref="StoreAccessRequirement"/> by comparing the current route's
/// <c>storeId</c> value with the caller's <c>store_id</c> claims.
/// </summary>
public sealed class StoreAccessHandler(IHttpContextAccessor contextAccessor)
    : AuthorizationHandler<StoreAccessRequirement>
{
    /// <inheritdoc/>
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        StoreAccessRequirement requirement)
    {
        if (!context.User.Identity?.IsAuthenticated ?? true)
        {
            return Task.CompletedTask;
        }

        // DRS workforce users can act on any store.
        var personaClaim = context.User.FindFirst(VorespantClaimTypes.Persona)?.Value;
        if (RoleParser.TryFromClaim(personaClaim, out var role) && role.IsDrsStaff())
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var httpContext = contextAccessor.HttpContext;
        if (httpContext is null)
        {
            return Task.CompletedTask;
        }

        var targetStoreId = httpContext.Request.RouteValues.TryGetValue("storeId", out var raw)
            ? raw?.ToString()
            : null;

        if (string.IsNullOrWhiteSpace(targetStoreId))
        {
            // No store scope on the route → nothing to enforce.
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var claimedStoreIds = context.User.FindAll(VorespantClaimTypes.StoreId).Select(c => c.Value);
        if (claimedStoreIds.Contains(targetStoreId, StringComparer.OrdinalIgnoreCase))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
