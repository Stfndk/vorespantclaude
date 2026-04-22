using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Vorespant.Api.Auth.Policies;
using Vorespant.Application.Ports;
using Vorespant.Domain;

namespace Vorespant.Api.Auth;

/// <summary>
/// Wires up the dual JWT bearer setup for Vores Pant:
/// <list type="bullet">
///   <item><description><see cref="ExternalScheme"/> — Entra External ID (store personas, external customers).</description></item>
///   <item><description><see cref="WorkforceScheme"/> — corporate Entra (DRS KS and TSG).</description></item>
/// </list>
/// An incoming bearer token is routed to the correct validator by inspecting its
/// <c>iss</c> claim, so callers never have to indicate which scheme to use.
/// </summary>
/// <remarks>
/// Defence-in-depth: APIM already validates JWTs, but the API re-validates using JWKS
/// so the API cannot be reached via any internal bypass (see <c>definition-of-done.md#Security</c>).
/// </remarks>
public static class AuthRegistration
{
    /// <summary>Scheme for tokens issued by Entra External ID.</summary>
    public const string ExternalScheme = "VorespantExternal";

    /// <summary>Scheme for tokens issued by the DRS workforce tenant.</summary>
    public const string WorkforceScheme = "VorespantWorkforce";

    /// <summary>Virtual scheme that routes the request to one of the two validators by <c>iss</c>.</summary>
    public const string MultiScheme = "Vorespant";

    /// <summary>Policy that demands a DRS workforce role (KS or TSG).</summary>
    public const string RequireDrsStaffPolicy = "RequireDrsStaff";

    /// <summary>Policy that demands the caller is bound to the target <c>storeId</c> route value.</summary>
    public const string RequireStorePolicy = "RequireStore";

    /// <summary>Policy that demands the caller is Købmand or above.</summary>
    public const string RequireKobmandOrAbovePolicy = "RequireKobmandOrAbove";

    /// <summary>
    /// Registers authentication, authorisation, the claims transformer and the user
    /// context accessor. Call this once from <c>Program.cs</c>.
    /// </summary>
    public static IServiceCollection AddVorespantAuth(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var external = configuration.GetSection("Auth:ExternalTenant");
        var workforce = configuration.GetSection("Auth:WorkforceTenant");

        services
            .AddAuthentication(opts =>
            {
                opts.DefaultScheme = MultiScheme;
                opts.DefaultChallengeScheme = MultiScheme;
            })
            .AddJwtBearer(ExternalScheme, opts => ConfigureJwt(opts, external))
            .AddJwtBearer(WorkforceScheme, opts => ConfigureJwt(opts, workforce))
            .AddPolicyScheme(MultiScheme, MultiScheme, opts =>
            {
                opts.ForwardDefaultSelector = context => SelectSchemeByIssuer(context, external, workforce);
            });

        services.AddAuthorization(opts =>
        {
            opts.DefaultPolicy = new AuthorizationPolicyBuilder(MultiScheme)
                .RequireAuthenticatedUser()
                .Build();

            opts.FallbackPolicy = opts.DefaultPolicy;

            opts.AddPolicy(RequireStorePolicy, p => p
                .AddAuthenticationSchemes(MultiScheme)
                .RequireAuthenticatedUser()
                .AddRequirements(new StoreAccessRequirement()));

            opts.AddPolicy(RequireDrsStaffPolicy, p => p
                .AddAuthenticationSchemes(MultiScheme)
                .RequireAuthenticatedUser()
                .RequireRole(VoresPantRole.DrsKs.ToString(), VoresPantRole.DrsTsg.ToString()));

            opts.AddPolicy(RequireKobmandOrAbovePolicy, p => p
                .AddAuthenticationSchemes(MultiScheme)
                .RequireAuthenticatedUser()
                .RequireRole(
                    VoresPantRole.Kobmand.ToString(),
                    VoresPantRole.Distriktchef.ToString(),
                    VoresPantRole.Hovedkontor.ToString(),
                    VoresPantRole.DrsKs.ToString(),
                    VoresPantRole.DrsTsg.ToString()));
        });

        services.AddSingleton<IAuthorizationHandler, StoreAccessHandler>();
        services.AddTransient<IClaimsTransformation, VorespantClaimsTransformation>();
        services.AddHttpContextAccessor();
        services.AddScoped<IUserContext, HttpUserContext>();

        return services;
    }

    /// <summary>Helper that builds a policy requiring any of the listed roles.</summary>
    /// <param name="roles">Roles that satisfy the policy. Must contain at least one.</param>
    public static AuthorizationPolicy RequireAny(params VoresPantRole[] roles)
    {
        ArgumentOutOfRangeException.ThrowIfZero(roles.Length);
        return new AuthorizationPolicyBuilder(MultiScheme)
            .RequireAuthenticatedUser()
            .RequireRole(roles.Select(r => r.ToString()))
            .Build();
    }

    private static void ConfigureJwt(JwtBearerOptions opts, IConfigurationSection section)
    {
        opts.Authority = section["Authority"];
        opts.Audience = section["Audience"];
        opts.RequireHttpsMetadata = true;
        opts.SaveToken = false;
        opts.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(2),
            NameClaimType = "name",
            RoleClaimType = ClaimTypes.Role,
        };
    }

    /// <summary>
    /// Peeks at the incoming bearer token's <c>iss</c> claim (without validating it
    /// — validation still runs in the forwarded scheme) and returns the matching
    /// scheme name. Falls back to <see cref="ExternalScheme"/> to fail closed with a
    /// consistent 401 shape when the issuer is unknown.
    /// </summary>
    private static string SelectSchemeByIssuer(
        HttpContext context,
        IConfigurationSection external,
        IConfigurationSection workforce)
    {
        var header = context.Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header) ||
            !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return ExternalScheme;
        }

        var token = header["Bearer ".Length..].Trim();
        try
        {
            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(token))
            {
                return ExternalScheme;
            }

            var issuer = handler.ReadJwtToken(token).Issuer ?? string.Empty;

            if (MatchesIssuer(issuer, workforce["Authority"]))
            {
                return WorkforceScheme;
            }
            if (MatchesIssuer(issuer, external["Authority"]))
            {
                return ExternalScheme;
            }
            return ExternalScheme;
        }
        catch
        {
            // Malformed token → let the default scheme fail it with a 401.
            return ExternalScheme;
        }
    }

    private static bool MatchesIssuer(string issuer, string? authority)
    {
        if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(issuer))
        {
            return false;
        }

        // Authorities look like https://login.microsoftonline.com/<tenant>/v2.0 ;
        // issuers look like https://login.microsoftonline.com/<tenant-guid>/v2.0 .
        // Match on the authority host prefix.
        var authorityHost = new Uri(authority).Host;
        return issuer.Contains(authorityHost, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Per-request <see cref="IUserContext"/> implementation backed by the current
/// <see cref="HttpContext.User"/>. Claim reads go through <see cref="VorespantClaimTypes"/>
/// — raw JWT claim names are only referenced in <see cref="VorespantClaimsTransformation"/>.
/// </summary>
internal sealed class HttpUserContext(IHttpContextAccessor accessor) : IUserContext
{
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    public string UserId =>
        Principal.FindFirst(VorespantClaimTypes.UserId)?.Value
        ?? Principal.FindFirst("oid")?.Value
        ?? Principal.FindFirst("sub")?.Value
        ?? string.Empty;

    public string? DisplayName => Principal.FindFirst("name")?.Value;

    public VoresPantRole Role =>
        RoleParser.TryFromClaim(Principal.FindFirst(VorespantClaimTypes.Persona)?.Value, out var r)
            ? r
            : VoresPantRole.Unknown;

    public string Persona => Principal.FindFirst(VorespantClaimTypes.Persona)?.Value ?? string.Empty;

    public IReadOnlyList<string> StoreIds =>
        Principal.FindAll(VorespantClaimTypes.StoreId).Select(c => c.Value).ToArray();

    public string? ChainId => Principal.FindFirst(VorespantClaimTypes.ChainId)?.Value;

    public bool IsDrsStaff => Role.IsDrsStaff();

    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;

    public bool CanAccessStore(string storeId)
    {
        if (!IsAuthenticated)
        {
            return false;
        }
        if (IsDrsStaff)
        {
            return true;
        }
        return StoreIds.Contains(storeId, StringComparer.OrdinalIgnoreCase);
    }
}
