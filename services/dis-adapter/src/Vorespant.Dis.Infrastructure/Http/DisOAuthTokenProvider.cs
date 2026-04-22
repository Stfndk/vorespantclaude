using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Vorespant.Dis.Infrastructure.Http;

/// <summary>
/// Acquires + caches OAuth2 bearer tokens for the DIS upstream using the
/// client-credentials flow. Singleton by design: the in-memory cache is the
/// source of truth for the whole process.
/// </summary>
/// <remarks>
/// <para>
/// A single <see cref="SemaphoreSlim"/> serialises token-refresh calls so a
/// burst of DIS requests at process start doesn't trigger <em>N</em> concurrent
/// token requests against the DIS tenant. The semaphore is held only during
/// the HTTP round-trip; the cached token is handed out lock-free on subsequent
/// calls.
/// </para>
/// <para>
/// Refresh skew (default 60 s) is subtracted from the advertised <c>expires_in</c>
/// so we never hand out a token that expires mid-flight. The skew is configurable
/// via <see cref="DisOptions.RefreshSkewSeconds"/>.
/// </para>
/// </remarks>
public sealed class DisOAuthTokenProvider : IDisOAuthTokenProvider, IDisposable
{
    /// <summary>Named HttpClient used to call the token endpoint. Kept separate so
    /// the facade clients don't accidentally inherit its base URL.</summary>
    public const string TokenHttpClientName = "dis-token";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly DisOptions _options;
    private readonly ILogger<DisOAuthTokenProvider> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _cachedToken;
    private DateTimeOffset _cachedTokenExpiresAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Creates the provider.
    /// </summary>
    /// <param name="httpClientFactory">Source of the <c>dis-token</c> named client.</param>
    /// <param name="options">DIS configuration — token URL, client credentials, skew.</param>
    /// <param name="logger">Logger for refresh / failure events.</param>
    public DisOAuthTokenProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<DisOptions> options,
        ILogger<DisOAuthTokenProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        if (_options.IsStubMode)
        {
            throw new InvalidOperationException(
                "DisOAuthTokenProvider was invoked in stub mode. The authenticating handler should " +
                "only be registered when Dis:BaseUrl is configured.");
        }

        // Fast path — cached token within skew.
        if (_cachedToken is not null && DateTimeOffset.UtcNow < _cachedTokenExpiresAt)
        {
            return _cachedToken;
        }

        await _refreshLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Re-check after acquiring the lock — another caller may have refreshed.
            if (_cachedToken is not null && DateTimeOffset.UtcNow < _cachedTokenExpiresAt)
            {
                return _cachedToken;
            }

            var (token, expiresAt) = await AcquireFreshTokenAsync(ct).ConfigureAwait(false);
            _cachedToken = token;
            _cachedTokenExpiresAt = expiresAt;

            _logger.LogInformation(
                "DIS OAuth token refreshed — expires at {ExpiresAt} (skew {SkewSeconds}s)",
                expiresAt,
                _options.RefreshSkewSeconds);

            return token;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// Makes the client-credentials POST to the token endpoint and returns the
    /// token + its skew-adjusted expiry.
    /// </summary>
    private async Task<(string Token, DateTimeOffset ExpiresAt)> AcquireFreshTokenAsync(CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient(TokenHttpClientName);

        using var request = new HttpRequestMessage(HttpMethod.Post, _options.TokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _options.ClientId,
                ["client_secret"] = _options.ClientSecret,
                ["scope"] = _options.Scope,
            }),
        };

        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content
            .ReadFromJsonAsync<TokenResponse>(cancellationToken: ct)
            .ConfigureAwait(false);

        if (payload is null || string.IsNullOrEmpty(payload.AccessToken) || payload.ExpiresIn <= 0)
        {
            throw new InvalidOperationException(
                "DIS token endpoint returned a payload with no access_token or no expires_in.");
        }

        var lifetimeSeconds = Math.Max(1, payload.ExpiresIn - _options.RefreshSkewSeconds);
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(lifetimeSeconds);
        return (payload.AccessToken, expiresAt);
    }

    /// <inheritdoc />
    public void Dispose() => _refreshLock.Dispose();

    /// <summary>
    /// Minimal projection of the OAuth2 token response — we only read what we need.
    /// </summary>
    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("token_type")]
        public string TokenType { get; set; } = string.Empty;
    }
}
