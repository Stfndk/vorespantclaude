using FluentAssertions;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Auth;

public sealed class RoleParserTests
{
    [Theory]
    [InlineData("flaskedreng", VoresPantRole.Flaskedreng)]
    [InlineData("Flaskedreng", VoresPantRole.Flaskedreng)]
    [InlineData("souschef", VoresPantRole.Souschef)]
    [InlineData("kobmand", VoresPantRole.Kobmand)]
    [InlineData("distriktchef", VoresPantRole.Distriktchef)]
    [InlineData("hovedkontor", VoresPantRole.Hovedkontor)]
    [InlineData("drs_ks", VoresPantRole.DrsKs)]
    [InlineData("drs_tsg", VoresPantRole.DrsTsg)]
    public void TryFromClaim_KnownValue_ReturnsTrue(string input, VoresPantRole expected)
    {
        RoleParser.TryFromClaim(input, out var role).Should().BeTrue();
        role.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("admin")]
    public void TryFromClaim_UnknownValue_ReturnsFalse(string? input)
    {
        RoleParser.TryFromClaim(input, out var role).Should().BeFalse();
        role.Should().Be(VoresPantRole.Unknown);
    }

    [Theory]
    [InlineData(VoresPantRole.DrsKs, true)]
    [InlineData(VoresPantRole.DrsTsg, true)]
    [InlineData(VoresPantRole.Kobmand, false)]
    [InlineData(VoresPantRole.Flaskedreng, false)]
    public void IsDrsStaff_ReturnsExpected(VoresPantRole role, bool expected) =>
        role.IsDrsStaff().Should().Be(expected);

    [Theory]
    [InlineData(VoresPantRole.Kobmand, true)]
    [InlineData(VoresPantRole.Distriktchef, true)]
    [InlineData(VoresPantRole.Hovedkontor, true)]
    [InlineData(VoresPantRole.Souschef, false)]
    [InlineData(VoresPantRole.Flaskedreng, false)]
    public void IsKobmandOrAbove_ReturnsExpected(VoresPantRole role, bool expected) =>
        role.IsKobmandOrAbove().Should().Be(expected);
}
