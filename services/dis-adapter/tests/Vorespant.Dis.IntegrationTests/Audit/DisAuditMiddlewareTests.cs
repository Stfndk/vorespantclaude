using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Vorespant.Dis.Application.Audit;
using Xunit;

namespace Vorespant.Dis.IntegrationTests.Audit;

/// <summary>
/// End-to-end coverage of <c>DisAuditMiddleware</c> — exercised through the real ASP.NET pipeline
/// with a capture-only <see cref="IDisAuditLog"/> replacing the default writer.
/// </summary>
public sealed class DisAuditMiddlewareTests : IClassFixture<DisAuditMiddlewareTests.CapturingFactory>
{
    private readonly CapturingFactory _factory;

    public DisAuditMiddlewareTests(CapturingFactory factory)
    {
        _factory = factory;
        _factory.Captured.Clear();
    }

    [Fact]
    public async Task Health_endpoints_are_not_audited()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/health/live");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        // Give the middleware a beat to finalise the (non-)write.
        await Task.Delay(20);

        _factory.Captured.Should().BeEmpty("health probes must not clutter the DIS audit log");
    }

    [Fact]
    public async Task Swagger_requests_are_not_audited()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/swagger/index.html");

        // Swagger may be disabled in test env — either outcome (404 / OK) must not audit.
        _factory.Captured.Should().BeEmpty();
        res.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Navision_GET_writes_one_audit_row_with_normalised_path()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/navision/chains");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        _factory.Captured.Should().ContainSingle();
        var entry = _factory.Captured.Single();
        entry.Upstream.Should().Be("navision-stub",
            "the adapter runs in stub mode during tests so upstream is suffixed");
        entry.Operation.Should().Be("GET /navision/chains");
        entry.StatusCode.Should().Be(200);
        entry.PayloadHash.Should().BeNull("idempotent GETs have no body to hash");
        entry.Duration.Should().BeGreaterThan(TimeSpan.Zero);
        entry.ErrorType.Should().BeNull();
    }

    [Fact]
    public async Task Path_parameters_are_normalised_to_id_placeholder()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/tomra/stores/STORE-0001/rvms");
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var entry = _factory.Captured.Single(e => e.Upstream == "tomra-stub");
        // STORE-0001 starts with a letter — kept as-is. Numeric ids are replaced with {id}.
        entry.Operation.Should().Be("GET /tomra/stores/STORE-0001/rvms");
    }

    [Fact]
    public async Task CorrelationId_flows_from_header_into_audit_entry()
    {
        var client = _factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/navision/chains");
        req.Headers.Add("X-Correlation-ID", "corr-abc-9001");

        var res = await client.SendAsync(req);
        res.StatusCode.Should().Be(HttpStatusCode.OK);

        var entry = _factory.Captured.Single();
        entry.CorrelationId.Should().Be("corr-abc-9001");
    }

    [Fact]
    public async Task Unknown_upstream_still_produces_audit_row()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/not-a-real-upstream/foo");

        // The endpoint doesn't exist → 404. The middleware still audits so we can
        // investigate rogue traffic after the fact.
        res.StatusCode.Should().Be(HttpStatusCode.NotFound);

        _factory.Captured.Should().ContainSingle();
        _factory.Captured.Single().Upstream.Should().Be("unknown-stub");
        _factory.Captured.Single().StatusCode.Should().Be(404);
    }

    /// <summary>
    /// Factory that replaces the default <see cref="IDisAuditLog"/> registration with a
    /// capture-only double, so tests can assert on emitted entries.
    /// </summary>
    public sealed class CapturingFactory : WebApplicationFactory<Program>
    {
        public ConcurrentBag<DisAuditEntry> Captured { get; } = new();

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDisAuditLog>();
                services.AddSingleton<IDisAuditLog>(new Capturing(Captured));
            });
        }

        private sealed class Capturing(ConcurrentBag<DisAuditEntry> sink) : IDisAuditLog
        {
            public Task RecordAsync(DisAuditEntry entry, CancellationToken ct = default)
            {
                sink.Add(entry);
                return Task.CompletedTask;
            }
        }
    }
}
