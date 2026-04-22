namespace Vorespant.Dis.Infrastructure.Http;

/// <summary>
/// Typed configuration for the real DIS HTTP clients. Bound from the <c>Dis</c>
/// configuration section (Key Vault secret references in staging/prod,
/// docker-compose env vars locally). All properties are optional so the adapter
/// can still boot in stub mode with empty values.
/// </summary>
/// <remarks>
/// <para>
/// Secret materialisation:
/// <list type="bullet">
/// <item><description><c>Dis:BaseUrl</c>  ← env <c>DIS_BASE_URL</c></description></item>
/// <item><description><c>Dis:TokenUrl</c> ← env <c>DIS_TOKEN_URL</c></description></item>
/// <item><description><c>Dis:ClientId</c> ← env <c>DIS_CLIENT_ID</c></description></item>
/// <item><description><c>Dis:ClientSecret</c> ← Key Vault reference on <c>DIS_CLIENT_SECRET</c></description></item>
/// <item><description><c>Dis:Scope</c> ← env <c>DIS_SCOPE</c> (default <c>api://dis/.default</c>)</description></item>
/// </list>
/// </para>
/// </remarks>
public sealed class DisOptions
{
    /// <summary>Configuration section name — passed to <c>IConfiguration.GetSection</c>.</summary>
    public const string SectionName = "Dis";

    /// <summary>Base URL of the real DIS API. Empty string ⇒ stub mode.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>OAuth2 token endpoint (client credentials flow).</summary>
    public string TokenUrl { get; set; } = string.Empty;

    /// <summary>Client id issued by the DIS tenant.</summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>Client secret — pulled from Key Vault at container-start time.</summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>OAuth2 scope for the token request. Defaults to the DIS-wide scope.</summary>
    public string Scope { get; set; } = "api://dis/.default";

    /// <summary>Safety margin applied before a cached token's expiry — we refresh this many seconds early.</summary>
    public int RefreshSkewSeconds { get; set; } = 60;

    /// <summary>Per-request timeout applied to the HTTP client (outside the Polly timeout strategy).</summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>True when no base URL is configured — the adapter is in stub mode.</summary>
    public bool IsStubMode => string.IsNullOrWhiteSpace(BaseUrl);
}
