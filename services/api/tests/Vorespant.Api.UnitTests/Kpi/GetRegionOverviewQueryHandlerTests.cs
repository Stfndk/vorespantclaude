using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Kpi.Queries;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Covers <see cref="GetRegionOverviewQueryHandler"/> — role scoping, empty
/// region handling, the intersection with the caller's accessible stores,
/// and rollup correctness.
/// </summary>
public class GetRegionOverviewQueryHandlerTests
{
    private const string Region = "21";
    private static readonly Guid StoreA = Guid.NewGuid();
    private static readonly Guid StoreB = Guid.NewGuid();
    private static readonly Guid StoreC = Guid.NewGuid();
    private static readonly DateOnly From = new(2026, 04, 01);
    private static readonly DateOnly To = new(2026, 04, 07);

    [Fact]
    public async Task Handle_rejects_Kobmand_role()
    {
        var handler = BuildForKobmand();

        var act = () => handler.Handle(new GetRegionOverviewQuery(Region, From, To), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_when_Distriktchef_sees_only_intersection_with_region_stores()
    {
        // Region contains A, B, C; Distriktchef token gives them A, B only.
        var handler = BuildFor(
            user: KpiTestFactory.Distriktchef(StoreA, StoreB),
            regionStores: new[] { StoreA, StoreB, StoreC },
            seeded: new[]
            {
                Row(StoreA, """{"visitsCompleted":2}"""),
                Row(StoreB, """{"visitsCompleted":4}"""),
                Row(StoreC, """{"visitsCompleted":99}"""),    // must be filtered out
            });

        var dto = await handler.Handle(new GetRegionOverviewQuery(Region, From, To), CancellationToken.None);

        dto.Stores.Select(s => s.StoreId).Should().BeEquivalentTo(new[] { StoreA, StoreB });
        dto.Totals.VisitsCompleted.Should().Be(6);
    }

    [Fact]
    public async Task Handle_when_empty_intersection_returns_zero_response_not_403()
    {
        var handler = BuildFor(
            user: KpiTestFactory.Distriktchef(Guid.NewGuid()),   // no overlap
            regionStores: new[] { StoreA, StoreB });

        var dto = await handler.Handle(new GetRegionOverviewQuery(Region, From, To), CancellationToken.None);

        dto.StoreCount.Should().Be(0);
        dto.Stores.Should().BeEmpty();
        dto.Totals.VisitsCompleted.Should().Be(0);
    }

    [Fact]
    public async Task Handle_when_Hovedkontor_bypasses_intersection()
    {
        var handler = BuildFor(
            user: KpiTestFactory.Hovedkontor(),
            regionStores: new[] { StoreA, StoreB, StoreC });

        var dto = await handler.Handle(new GetRegionOverviewQuery(Region, From, To), CancellationToken.None);

        dto.StoreCount.Should().Be(3);
    }

    [Fact]
    public async Task Handle_rejects_whitespace_region_id()
    {
        var handler = BuildFor(user: KpiTestFactory.DrsStaff(), regionStores: Array.Empty<Guid>());

        var act = () => handler.Handle(new GetRegionOverviewQuery("   ", From, To), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    private static KpiSnapshot Row(Guid storeId, string json) =>
        new(Guid.NewGuid(), From.AddDays(1), "store", storeId, json, DateTimeOffset.UtcNow);

    private static GetRegionOverviewQueryHandler BuildForKobmand()
    {
        return BuildFor(
            user: KpiTestFactory.KobmandWithStores(StoreA),
            regionStores: new[] { StoreA });
    }

    private static GetRegionOverviewQueryHandler BuildFor(
        Vorespant.Application.Ports.IUserContext user,
        Guid[] regionStores,
        IReadOnlyList<KpiSnapshot>? seeded = null)
    {
        var snapshots = Substitute.For<IKpiSnapshotRepository>();
        snapshots.QueryAsync("store", Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<KpiSnapshot>>(seeded ?? Array.Empty<KpiSnapshot>()));

        var stores = Substitute.For<IKpiStoreDirectory>();
        stores.GetStoreIdsForRegionAsync(Region, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Guid>>(regionStores));
        stores.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = (IReadOnlyCollection<Guid>)call[0];
                return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                    ids.ToDictionary(id => id, id => $"Store {id.ToString()[..4]}"));
            });

        return new GetRegionOverviewQueryHandler(
            snapshots, stores, user,
            KpiTestFactory.TransparentCache(),
            KpiTestFactory.DefaultOptions(),
            KpiTestFactory.Logger<GetRegionOverviewQueryHandler>());
    }
}
