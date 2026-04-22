using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace Vorespant.Api.IntegrationTests.Smoke;

/// <summary>
/// Smoke tests for the three health endpoints (live / ready / human).
/// </summary>
/// <remarks>
/// Environment variables are cleared before constructing the factory so the default
/// configuration has no SQL / Redis / Service Bus dependencies and readiness should
/// return 200 out of the box. One test forces a failing check into the DI container
/// to verify that the /health/ready endpoint reports 503 with the failing check name.
/// </remarks>
[Trait("Category", "Smoke")]
public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("SQL_CONNECTION", null);
        Environment.SetEnvironmentVariable("REDIS_CONNECTION", null);
        Environment.SetEnvironmentVariable("SERVICEBUS_FQNS", null);
        Environment.SetEnvironmentVariable("SERVICEBUS_OUTBOX_QUEUE", null);
        _factory = factory;
    }

    [Fact]
    public async Task Get_HealthLive_Returns200()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/health/live");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_HealthReady_WithNoDependencies_Returns200()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/health/ready");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_Health_ReturnsServiceMetadata()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        doc.RootElement.TryGetProperty("version", out _).Should().BeTrue();
        doc.RootElement.TryGetProperty("uptime", out _).Should().BeTrue();
        doc.RootElement.TryGetProperty("timestamp", out _).Should().BeTrue();
        doc.RootElement.TryGetProperty("checks", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Get_HealthReady_WhenDependencyFails_Returns503WithCheckName()
    {
        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddHealthChecks().AddCheck(
                    name: "deliberate-failing-dep",
                    instance: new FailingCheck(),
                    failureStatus: HealthStatus.Unhealthy,
                    tags: new[] { "ready" });
            });
        });

        var client = customFactory.CreateClient();
        var response = await client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("deliberate-failing-dep");
        body.Should().Contain("Unhealthy");
    }

    private sealed class FailingCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(HealthCheckResult.Unhealthy("deliberate failure for test"));
    }
}
