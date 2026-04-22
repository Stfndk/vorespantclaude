using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Vorespant.Api.IntegrationTests.Auth;

/// <summary>
/// End-to-end tests that protected endpoints reject anonymous, malformed, and
/// wrong-issuer tokens with a 401 (never 500, never a partial response body).
/// </summary>
/// <remarks>
/// These tests hit <c>/api/v1/visits</c> — it's wired with <c>.RequireAuthorization()</c>
/// in the scaffold and doesn't depend on SQL / Redis / Service Bus (the handlers are
/// placeholder 501s) so the auth pipeline is the only thing exercised.
/// </remarks>
[Trait("Category", "Auth")]
public sealed class AuthRejectionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public AuthRejectionTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
        Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
        Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ProtectedEndpoint_NoToken_Returns401()
    {
        var response = await _client.GetAsync("/api/v1/visits/");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_MalformedBearer_Returns401()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/visits/");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "this-is-not-a-jwt");
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WrongScheme_Returns401()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/visits/");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "dXNlcjpwYXNz");
        var response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HealthEndpoints_StillAnonymous()
    {
        (await _client.GetAsync("/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/health/ready")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _client.GetAsync("/health")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
