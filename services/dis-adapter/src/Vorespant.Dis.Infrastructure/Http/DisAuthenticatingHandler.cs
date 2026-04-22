using System.Net.Http.Headers;
using Vorespant.Common;

namespace Vorespant.Dis.Infrastructure.Http;

/// <summary>
/// <see cref="DelegatingHandler"/> that attaches the DIS OAuth bearer token + the
/// ambient correlation id to every outbound request. Sits in the typed-client
/// pipeline <b>before</b> the resilience handler so retries re-read the token
/// and pick up any refresh that happened between attempts.
/// </summary>
/// <remarks>
/// <para>
/// Header layout:
/// <list type="bullet">
/// <item><description><c>Authorization: Bearer &lt;token&gt;</c> — from <see cref="IDisOAuthTokenProvider"/>.</description></item>
/// <item><description><c>X-Correlation-ID</c> — from <see cref="ICorrelationAccessor"/>. End-to-end trace stays intact.</description></item>
/// </list>
/// </para>
/// <para>
/// When the token provider throws (network failure, bad credentials), the handler
/// lets the exception propagate so the outer Polly pipeline can retry or short-circuit.
/// </para>
/// </remarks>
public sealed class DisAuthenticatingHandler : DelegatingHandler
{
    private readonly IDisOAuthTokenProvider _tokenProvider;
    private readonly ICorrelationAccessor _correlation;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="tokenProvider">Source of the bearer token.</param>
    /// <param name="correlation">Source of the ambient correlation id.</param>
    public DisAuthenticatingHandler(
        IDisOAuthTokenProvider tokenProvider,
        ICorrelationAccessor correlation)
    {
        ArgumentNullException.ThrowIfNull(tokenProvider);
        ArgumentNullException.ThrowIfNull(correlation);
        _tokenProvider = tokenProvider;
        _correlation = correlation;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Don't overwrite an explicitly-set correlation (makes tests + manual curl
        // easier), but otherwise stamp the ambient one so DIS sees the same id as
        // APIM → API → DIS adapter.
        if (!request.Headers.Contains("X-Correlation-ID"))
        {
            request.Headers.Add("X-Correlation-ID", _correlation.Current.CorrelationId);
        }

        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
