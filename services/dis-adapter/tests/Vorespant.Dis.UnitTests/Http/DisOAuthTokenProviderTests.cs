using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Vorespant.Dis.Infrastructure.Http;
using Xunit;

namespace Vorespant.Dis.UnitTests.Http;

/// <summary>
/// Covers <see cref="DisOAuthTokenProvider"/>'s cache, refresh, concurrency, and
/// stub-mode protection. Uses a <see cref="CannedTokenHandler"/> so tests don't
/// rely on the real DIS OAuth endpoint.
/// </summary>
public sealed class DisOAuthTokenProviderTests
{
    [Fact]
    public async Task First_Call_Acquires_Token()
    {
        var handler = new CannedTokenHandler("token-A", expiresIn: 3600);
        var sut = CreateProvider(handler, out _);

        var token = await sut.GetAccessTokenAsync();

        token.Should().Be("token-A");
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Second_Call_Within_Skew_Returns_Cached_Token()
    {
        var handler = new CannedTokenHandler("token-A", expiresIn: 3600);
        var sut = CreateProvider(handler, out _);

        var first = await sut.GetAccessTokenAsync();
        var second = await sut.GetAccessTokenAsync();

        first.Should().Be("token-A");
        second.Should().Be("token-A");
        handler.CallCount.Should().Be(1, "cached token is within skew — no refresh expected");
    }

    [Fact]
    public async Task Token_Refreshes_After_Skew_Expires()
    {
        // expires_in=65, skew=60 → cached lifetime is 5s. Give the provider a fresh
        // token response, wait for the cache to lapse, and confirm the second call
        // triggered a refresh.
        var handler = new CannedTokenHandler("token-first", expiresIn: 65);
        var sut = CreateProvider(handler, out _, refreshSkewSeconds: 60);

        var first = await sut.GetAccessTokenAsync();
        first.Should().Be("token-first");

        handler.NextResponse("token-second", expiresIn: 3600);
        await Task.Delay(TimeSpan.FromSeconds(6));

        var second = await sut.GetAccessTokenAsync();
        second.Should().Be("token-second");
        handler.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task Concurrent_First_Calls_Only_Trigger_One_Refresh()
    {
        var handler = new CannedTokenHandler("token-A", expiresIn: 3600, artificialDelayMs: 50);
        var sut = CreateProvider(handler, out _);

        var tasks = Enumerable.Range(0, 20)
            .Select(_ => sut.GetAccessTokenAsync())
            .ToArray();
        var results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(t => t == "token-A");
        handler.CallCount.Should().Be(1,
            "the refresh semaphore should serialise the cold-start stampede");
    }

    [Fact]
    public async Task Stub_Mode_Throws_On_Access()
    {
        // No BaseUrl ⇒ IsStubMode ⇒ provider should reject calls before reaching the wire.
        var handler = new CannedTokenHandler("should-never-be-called", expiresIn: 3600);
        var sut = CreateProvider(handler, out _, baseUrl: string.Empty);

        var act = async () => await sut.GetAccessTokenAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*stub mode*");
        handler.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Http_Failure_Propagates()
    {
        var handler = new CannedTokenHandler(HttpStatusCode.Unauthorized);
        var sut = CreateProvider(handler, out _);

        var act = async () => await sut.GetAccessTokenAsync();

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task Empty_Access_Token_Throws_Invalid_Operation()
    {
        var handler = new CannedTokenHandler(string.Empty, expiresIn: 3600);
        var sut = CreateProvider(handler, out _);

        var act = async () => await sut.GetAccessTokenAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*no access_token*");
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    private static DisOAuthTokenProvider CreateProvider(
        CannedTokenHandler handler,
        out IHttpClientFactory factory,
        int refreshSkewSeconds = 60,
        string baseUrl = "https://dis.example.com")
    {
        var services = new ServiceCollection();
        services.AddHttpClient(DisOAuthTokenProvider.TokenHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        var sp = services.BuildServiceProvider();
        factory = sp.GetRequiredService<IHttpClientFactory>();

        var options = Options.Create(new DisOptions
        {
            BaseUrl = baseUrl,
            TokenUrl = "https://login.example.com/oauth/token",
            ClientId = "dis-client",
            ClientSecret = "dis-secret",
            Scope = "api://dis/.default",
            RefreshSkewSeconds = refreshSkewSeconds,
        });

        return new DisOAuthTokenProvider(
            factory,
            options,
            NullLogger<DisOAuthTokenProvider>.Instance);
    }

    /// <summary>
    /// Scripted HttpMessageHandler that returns canned token responses and counts calls.
    /// </summary>
    private sealed class CannedTokenHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses = new();
        private readonly int _artificialDelayMs;

        public int CallCount { get; private set; }

        public CannedTokenHandler(string accessToken, int expiresIn, int artificialDelayMs = 0)
        {
            _artificialDelayMs = artificialDelayMs;
            Enqueue(accessToken, expiresIn);
            // Default a second canned response so tests that trigger a refresh don't
            // fall off the end of the queue.
            Enqueue(accessToken, expiresIn);
        }

        public CannedTokenHandler(HttpStatusCode statusCode)
        {
            _responses.Enqueue(() => new HttpResponseMessage(statusCode));
        }

        public void NextResponse(string accessToken, int expiresIn)
        {
            _responses.Clear();
            Enqueue(accessToken, expiresIn);
            Enqueue(accessToken, expiresIn);
        }

        private void Enqueue(string accessToken, int expiresIn)
        {
            _responses.Enqueue(() =>
            {
                var body = JsonSerializer.Serialize(new
                {
                    access_token = accessToken,
                    expires_in = expiresIn,
                    token_type = "Bearer",
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
                };
            });
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            if (_artificialDelayMs > 0)
            {
                await Task.Delay(_artificialDelayMs, cancellationToken).ConfigureAwait(false);
            }

            if (_responses.Count == 0)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }
            return _responses.Dequeue()();
        }
    }
}
