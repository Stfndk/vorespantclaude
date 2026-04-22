namespace Vorespant.Dis.Infrastructure.Http;

/// <summary>
/// Issues OAuth2 bearer tokens for outbound DIS calls. Abstracted so the
/// <see cref="DisAuthenticatingHandler"/> can be unit-tested without reaching
/// the real token endpoint.
/// </summary>
public interface IDisOAuthTokenProvider
{
    /// <summary>
    /// Returns a cached token if one is still within its refresh skew, otherwise
    /// acquires a fresh one via the client-credentials grant.
    /// </summary>
    /// <param name="ct">Cancellation propagated from the triggering request.</param>
    /// <returns>Access token string — ready to place in an <c>Authorization: Bearer</c> header.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the adapter is in stub mode (no BaseUrl) — the handler should
    /// never be invoked in stub mode, and this exception makes that contract violation obvious.
    /// </exception>
    /// <exception cref="HttpRequestException">
    /// Propagated from the token-endpoint call. Wrapped in the Polly pipeline so it
    /// participates in retries + circuit breaking.
    /// </exception>
    Task<string> GetAccessTokenAsync(CancellationToken ct = default);
}
