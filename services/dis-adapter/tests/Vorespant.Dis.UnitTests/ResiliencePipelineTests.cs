using FluentAssertions;
using Vorespant.Dis.Infrastructure;
using Xunit;

namespace Vorespant.Dis.UnitTests;

public sealed class ResiliencePipelineTests
{
    [Fact]
    public void Pipeline_Can_Be_Built()
    {
        var pipeline = DisResiliencePipeline.Build();
        pipeline.Should().NotBeNull();
    }
}
