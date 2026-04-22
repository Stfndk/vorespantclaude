using System.Net;
using FluentAssertions;
using Vorespant.Common;
using Vorespant.Dis.Infrastructure.Http;
using Xunit;

namespace Vorespant.Dis.UnitTests.Http;

/// <summary>
/// Verifies the <see cref="DisAuthenticatingHandler"/> attaches the bearer token and
/// correlation id, and does not clobber an explicitly-set correlation id.
/// </summary>
public sealed class DisAuthenticatingHandlerTests
{
    [Fact]
    public async Task Attaches_Bearer_Token_And_Correlation()
    {
        var capture = new CapturingInnerHandler();
        var accessor = new AsyncLocalCorrelationAccessor();
        accessor.SetContext(new CorrelationContext { CorrelationId = "corr-123", UserId = "user-hash" });

        var sut = new DisAuthenticatingHandler(new StaticTokenProvider("abc-token"), accessor)
        {
            InnerHandler = capture,
        };

        using var client = new HttpMessageInvoker(sut);
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://dis.example.com/navision/chains");
        await client.SendAsync(req, CancellationToken.None);

        capture.LastRequest!.Headers.Authorization!.Scheme.Should().Be("Bearer");
        capture.LastRequest!.Headers.Authorization!.Parameter.Should().Be("abc-token");
        capture.LastRequest!.Headers.GetValues("X-Correlation-ID").Should().ContainSingle()
            .Which.Should().Be("corr-123");
    }

    [Fact]
    public async Task Preserves_Existing_Correlation_Id_Header()
    {
        var capture = new CapturingInnerHandler();
        var accessor = new AsyncLocalCorrelationAccessor();
        accessor.SetContext(new CorrelationContext { CorrelationId = "ambient-corr", UserId = "user" });

        var sut = new DisAuthenticatingHandler(new StaticTokenProvider("t"), accessor)
        {
            InnerHandler = capture,
        };

        using var client = new HttpMessageInvoker(sut);
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://dis.example.com/x");
        req.Headers.Add("X-Correlation-ID", "explicit-corr");

        await client.SendAsync(req, CancellationToken.None);

        capture.LastRequest!.Headers.GetValues("X-Correlation-ID").Should().ContainSingle()
            .Which.Should().Be("explicit-corr");
    }

    [Fact]
    public async Task Token_Provider_Exception_Propagates()
    {
        var capture = new CapturingInnerHandler();
        var accessor = new AsyncLocalCorrelationAccessor();
        accessor.SetContext(new CorrelationContext { CorrelationId = "c", UserId = "u" });

        var sut = new DisAuthenticatingHandler(
            new ThrowingTokenProvider(new HttpRequestException("token endpoint down")),
            accessor)
        {
            InnerHandler = capture,
        };

        using var client = new HttpMessageInvoker(sut);
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://dis.example.com/x");

        var act = async () => await client.SendAsync(req, CancellationToken.None);

        await act.Should().ThrowAsync<HttpRequestException>()
            .WithMessage("token endpoint down");
        capture.LastRequest.Should().BeNull("the token failure should short-circuit the pipeline");
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private sealed class StaticTokenProvider(string token) : IDisOAuthTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct = default) =>
            Task.FromResult(token);
    }

    private sealed class ThrowingTokenProvider(Exception ex) : IDisOAuthTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct = default) =>
            Task.FromException<string>(ex);
    }

    private sealed class CapturingInnerHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
