using FluentAssertions;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests;

public sealed class PersonasTests
{
    [Fact]
    public void StorePersonas_ContainsFiveRoles() =>
        Personas.StorePersonas.Should().HaveCount(5);

    [Fact]
    public void DrsPersonas_ContainsKsAndTsg() =>
        Personas.DrsPersonas.Should().Contain([Personas.DrsKs, Personas.DrsTsg]);
}
