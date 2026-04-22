using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Vorespant.Dis.IntegrationTests.Smoke;

/// <summary>
/// Smoke tests that exercise every stubbed facade endpoint through the real pipeline.
/// If these pass, the container is deployable and correlation IDs flow end-to-end.
/// </summary>
public sealed class FacadeSmokeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public FacadeSmokeTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Health_Live_Returns_200()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/health/live");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Health_Ready_Returns_StubMode()
    {
        var client = _factory.CreateClient();
        var res = await client.GetFromJsonAsync<Dictionary<string, string>>("/health/ready");
        res!["mode"].Should().Be("stub");
    }

    [Fact]
    public async Task Navision_Chains_Returns_SampleChains()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/navision/chains");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadAsStringAsync();
        body.Should().Contain("Netto").And.Contain("Rema 1000");
    }

    [Fact]
    public async Task Tomra_Rvms_Returns_Data_For_Store()
    {
        var client = _factory.CreateClient();
        var res = await client.GetAsync("/tomra/stores/STORE-0001/rvms");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadAsStringAsync();
        body.Should().Contain("RVM-0001");
    }

    [Fact]
    public async Task CorrelationId_Is_Echoed_When_Provided()
    {
        var client = _factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        req.Headers.Add("X-Correlation-ID", "test-abc-123");
        var res = await client.SendAsync(req);
        res.Headers.GetValues("X-Correlation-ID").Should().ContainSingle(v => v == "test-abc-123");
    }
}
