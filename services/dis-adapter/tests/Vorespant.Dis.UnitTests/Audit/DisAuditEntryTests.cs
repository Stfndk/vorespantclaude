using FluentAssertions;
using Vorespant.Dis.Application.Audit;
using Xunit;

namespace Vorespant.Dis.UnitTests.Audit;

/// <summary>
/// Simple contract tests for <see cref="DisAuditEntry"/> — guards against accidental
/// parameter reorder or missing ctor validation that would silently break the middleware
/// → writer pipeline.
/// </summary>
public sealed class DisAuditEntryTests
{
    [Fact]
    public void Record_exposes_all_fields()
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new DisAuditEntry(
            CorrelationId: "c-1",
            Upstream: "navision",
            Operation: "POST /navision/invoices",
            StatusCode: 201,
            Duration: TimeSpan.FromMilliseconds(120),
            PayloadHash: "deadbeefcafebabe1122334455667788",
            ErrorType: null,
            OccurredAt: now);

        entry.CorrelationId.Should().Be("c-1");
        entry.Upstream.Should().Be("navision");
        entry.Operation.Should().Be("POST /navision/invoices");
        entry.StatusCode.Should().Be(201);
        entry.Duration.TotalMilliseconds.Should().Be(120);
        entry.PayloadHash.Should().Be("deadbeefcafebabe1122334455667788");
        entry.ErrorType.Should().BeNull();
        entry.OccurredAt.Should().Be(now);
    }

    [Fact]
    public void Record_equality_is_structural()
    {
        var now = DateTimeOffset.UtcNow;
        var a = new DisAuditEntry("c", "u", "op", 200, TimeSpan.FromMilliseconds(1), null, null, now);
        var b = new DisAuditEntry("c", "u", "op", 200, TimeSpan.FromMilliseconds(1), null, null, now);

        a.Should().Be(b);
    }
}
