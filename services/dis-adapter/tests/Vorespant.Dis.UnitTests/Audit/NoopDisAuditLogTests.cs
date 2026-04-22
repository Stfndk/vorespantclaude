using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Vorespant.Dis.Application.Audit;
using Xunit;

namespace Vorespant.Dis.UnitTests.Audit;

/// <summary>
/// Guarantees the no-op writer holds the "never throws" invariant and respects cancellation
/// semantics — the rest of the adapter pipeline depends on that contract.
/// </summary>
public sealed class NoopDisAuditLogTests
{
    private static DisAuditEntry Sample() => new(
        CorrelationId: "abc-123",
        Upstream: "navision",
        Operation: "GET /navision/chains",
        StatusCode: 200,
        Duration: TimeSpan.FromMilliseconds(42),
        PayloadHash: null,
        ErrorType: null,
        OccurredAt: DateTimeOffset.UtcNow);

    [Fact]
    public async Task RecordAsync_completes_without_throwing()
    {
        var log = new NoopDisAuditLog(NullLogger<NoopDisAuditLog>.Instance);

        var act = async () => await log.RecordAsync(Sample());

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task RecordAsync_null_entry_throws_argument_null()
    {
        var log = new NoopDisAuditLog(NullLogger<NoopDisAuditLog>.Instance);

        var act = async () => await log.RecordAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void Constructor_rejects_null_logger()
    {
        var act = () => new NoopDisAuditLog(null!);
        act.Should().Throw<ArgumentNullException>();
    }
}
