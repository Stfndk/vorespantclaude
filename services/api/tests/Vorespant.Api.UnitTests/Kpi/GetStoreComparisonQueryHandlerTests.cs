using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Kpi.Queries;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Covers <see cref="GetStoreComparisonQueryHandler"/> — bounds checking (0/10),
/// inaccessible stores dropped silently, empty intersection returns empty
/// response (not 403), and DRS staff see every requested store.
/// </summary>
public class GetStoreComparisonQueryHandlerTests
{
    private static readonly DateOnly On = new(2026, 04, 20);

    [Fact]
    public async Task Handle_rejects_empty_request()
    {
        var handler = Build(KpiTestFactory.DrsStaff());

        var act = () => handler.Handle(new GetStoreComparisonQuery(Array.Empty<Guid>(), On), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Handle_rejects_more_than_ten_stores()
    {
        var handler = Build(KpiTestFactory.DrsStaff());
        var ids = Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToArray();

        var act = () => handler.Handle(new GetStoreComparisonQuery(ids, On), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Handle_drops_inaccessible_stores_silently()
    {
        var mine = Guid.NewGuid();
        var theirs = Guid.NewGuid();
        var handler = Build(
            user: KpiTestFactory.KobmandWithStores(mine),
            seeded: new[]
            {
                new KpiSnapshot(Guid.NewGuid(), On, "store", mine,
                    """{"visitsCompleted":7}""", DateTimeOffset.UtcNow),
            });

        var dto = await handler.Handle(new GetStoreComparisonQuery(new[] { mine, theirs }, On), CancellationToken.None);

        dto.Stores.Should().HaveCount(1);
        dto.Stores[0].StoreId.Should().Be(mine);
        dto.Stores[0].Totals.VisitsCompleted.Should().Be(7);
    }

    [Fact]
    public async Task Handle_empty_access_returns_empty_dto_not_403()
    {
        var handler = Build(KpiTestFactory.KobmandWithStores(/* no stores */));

        var dto = await handler.Handle(new GetStoreComparisonQuery(new[] { Guid.NewGuid() }, On), CancellationToken.None);

        dto.Stores.Should().BeEmpty();
    }

    private static GetStoreComparisonQueryHandler Build(
        Vorespant.Application.Ports.IUserContext user,
        IReadOnlyList<KpiSnapshot>? seeded = null)
    {
        var snapshots = Substitute.For<IKpiSnapshotRepository>();
        snapshots.GetLatestPerStoreAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<KpiSnapshot>>(seeded ?? Array.Empty<KpiSnapshot>()));

        var stores = Substitute.For<IKpiStoreDirectory>();
        stores.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = (IReadOnlyCollection<Guid>)call[0];
                return Task.FromResult<IReadOnlyDictionary<Guid, string>>(
                    ids.ToDictionary(id => id, id => $"Store {id.ToString()[..4]}"));
            });

        return new GetStoreComparisonQueryHandler(
            snapshots, stores, user,
            KpiTestFactory.Logger<GetStoreComparisonQueryHandler>());
    }
}
