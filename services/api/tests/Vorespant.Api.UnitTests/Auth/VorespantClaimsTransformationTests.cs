using System.Security.Claims;
using FluentAssertions;
using Vorespant.Api.Auth;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Auth;

public sealed class VorespantClaimsTransformationTests
{
    private readonly VorespantClaimsTransformation _sut = new();

    [Fact]
    public async Task TransformAsync_ExternalIdToken_NormalisesPersonaAndStoreIds()
    {
        var identity = new ClaimsIdentity(authenticationType: "Test");
        identity.AddClaim(new Claim("oid", "f5d9-user-id"));
        identity.AddClaim(new Claim("extension_persona", "Kobmand"));
        identity.AddClaim(new Claim("extension_store_ids", "S001;S002"));
        identity.AddClaim(new Claim("extension_chain_id", "chain-7"));
        var principal = new ClaimsPrincipal(identity);

        var transformed = await _sut.TransformAsync(principal);

        transformed.FindFirst(VorespantClaimTypes.Persona)!.Value.Should().Be("kobmand");
        transformed.FindAll(VorespantClaimTypes.StoreId).Select(c => c.Value)
            .Should().BeEquivalentTo(["S001", "S002"]);
        transformed.FindFirst(VorespantClaimTypes.ChainId)!.Value.Should().Be("chain-7");
        transformed.FindFirst(VorespantClaimTypes.UserId)!.Value.Should().Be("f5d9-user-id");
        transformed.IsInRole(VoresPantRole.Kobmand.ToString()).Should().BeTrue();
    }

    [Fact]
    public async Task TransformAsync_WorkforceToken_AddsDrsRoleClaim()
    {
        var identity = new ClaimsIdentity(authenticationType: "Test");
        identity.AddClaim(new Claim("sub", "drs-user"));
        identity.AddClaim(new Claim(ClaimTypes.Role, "drs_ks"));
        var principal = new ClaimsPrincipal(identity);

        var transformed = await _sut.TransformAsync(principal);

        transformed.FindFirst(VorespantClaimTypes.Persona)!.Value.Should().Be("drs_ks");
        transformed.IsInRole(VoresPantRole.DrsKs.ToString()).Should().BeTrue();
    }

    [Fact]
    public async Task TransformAsync_UnauthenticatedPrincipal_IsNoOp()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity());

        var result = await _sut.TransformAsync(principal);

        result.FindFirst(VorespantClaimTypes.Persona).Should().BeNull();
    }

    [Fact]
    public async Task TransformAsync_IsIdempotent()
    {
        var identity = new ClaimsIdentity(authenticationType: "Test");
        identity.AddClaim(new Claim("oid", "user-1"));
        identity.AddClaim(new Claim("extension_persona", "souschef"));
        var principal = new ClaimsPrincipal(identity);

        var first = await _sut.TransformAsync(principal);
        var second = await _sut.TransformAsync(first);

        second.FindAll(VorespantClaimTypes.Persona).Should().HaveCount(1);
    }
}
