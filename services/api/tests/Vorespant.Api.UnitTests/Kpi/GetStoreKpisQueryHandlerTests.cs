using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Kpi.Queries;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Covers <see cref="GetStoreKpisQueryHandler"/> — window validation,
/// per-store access enforcement, zero-fill of missing days, totals roll-up,
/// and the shape of the Redis cache key.
/// </summary>
public class GetStoreKpisQueryHandlerTests
{
    private static readonly Guid Store = Guid.NewGuid();
    private static readonly DateOnly From = new(2026, 04, 01);
    private static readonly DateOnly To = new(2026, 04, 03);

    [Fact]
    public async Task Handle_rejects_inaccessible_store()
    {
        var handler = Build(accessible: Array.Empty<Guid>());

        var act = () => handler.Handle(new GetStoreKpisQuery(Store, From, To), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_rejects_inverted_window()
    {
        var handler = Build(accessible: new[] { Store });

        var act = () => handler.Handle(new GetStoreKpisQuery(Store, To, From), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Handle_returns_zero_filled_series_across_the_window()
    {
        var handler = Build(
            accessible: new[] { Store },
            seeded: new[]
            {
                new KpiSnapshot(Guid.NewGuid(), new DateOnly(2026,04,02), "store", Store,
                    """{"visitsCompleted":5,"visitsAutoApproved":3}""", DateTimeOffset.UtcNow),
            });

        var dto = await handler.Handle(new GetStoreKpisQuery(Store, From, To), CancellationToken.None);

        dto.DailySeries.Should().HaveCount(3);
        dto.DailySeries[0].Metrics.VisitsCompleted.Should().Be(0);     // Apr 1 — no row
        dto.DailySeries[1].Metrics.VisitsCompleted.Should().Be(5);     // Apr 2
        dto.DailySeries[2].Metrics.VisitsCompleted.Should().Be(0);     // Apr 3 — no row
        dto.Totals.VisitsCompleted.Should().Be(5);
        dto.Totals.VisitsAutoApproved.Should().Be(3);
    }

    [Fact]
    public async Task Handle_builds_cache_key_with_date_range()
    {
        var cache = KpiTestFactory.TransparentCache();
        var handler = Build(accessible: new[] { Store }, cache: cache);

        await handler.Handle(new GetStoreKpisQuery(Store, From, To), CancellationToken.None);

        cache.LastBuiltKey.Should().Be($"kpi:store:{Store:N}:20260401:20260403");
        cache.GetOrSetCalls.Should().Be(1);
    }

    /// <summary>Builds a handler with controllable store access + optional seeded rows.</summary>
    private static GetStoreKpisQueryHandler Build(
        Guid[] accessible,
        IReadOnlyList<KpiSnapshot>? seeded = null,
        TransparentCacheService? cache = null)
    {
        var snapshots = Substitute.For<IKpiSnapshotRepository>();
        snapshots.QueryAsync("store", Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<KpiSnapshot>>(seeded ?? Array.Empty<KpiSnapshot>()));

        var stores = Substitute.For<IKpiStoreDirectory>();
        stores.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                new Dictionary<Guid, string> { [Store] = "Netto Amagerbro" }));

        var user = KpiTestFactory.KobmandWithStores(accessible);
        return new GetStoreKpisQueryHandler(
            snapshots, stores, user,
            cache ?? KpiTestFactory.TransparentCache(),
            KpiTestFactory.DefaultOptions(),
            KpiTestFactory.Logger<GetStoreKpisQueryHandler>());
    }
}
