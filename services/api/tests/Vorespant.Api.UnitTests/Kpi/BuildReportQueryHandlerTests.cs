using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Application.Kpi;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Application.Kpi.Queries;
using Vorespant.Common;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Covers <see cref="BuildReportQueryHandler"/> — caller-scoped store
/// resolution, row cap enforcement, empty-store empty-file semantics, and
/// delegation to <see cref="IKpiReportRenderer"/>.
/// </summary>
public class BuildReportQueryHandlerTests
{
    private static readonly Guid StoreA = Guid.NewGuid();
    private static readonly Guid StoreB = Guid.NewGuid();
    private static readonly DateOnly From = new(2026, 04, 01);
    private static readonly DateOnly To = new(2026, 04, 07);

    [Fact]
    public async Task Handle_filters_stores_by_access_for_Kobmand()
    {
        var captured = new List<Guid>();
        var handler = Build(
            user: KpiTestFactory.KobmandWithStores(StoreA),
            captureAccessible: ids => captured.AddRange(ids));

        await handler.Handle(
            new BuildReportQuery(new[] { StoreA, StoreB }, From, To, ReportFormat.Csv),
            CancellationToken.None);

        captured.Should().BeEquivalentTo(new[] { StoreA });
    }

    [Fact]
    public async Task Handle_empty_request_falls_back_to_user_store_ids_for_Kobmand()
    {
        var captured = new List<Guid>();
        var handler = Build(
            user: KpiTestFactory.KobmandWithStores(StoreA, StoreB),
            captureAccessible: ids => captured.AddRange(ids));

        await handler.Handle(
            new BuildReportQuery(Array.Empty<Guid>(), From, To, ReportFormat.Csv),
            CancellationToken.None);

        captured.Should().BeEquivalentTo(new[] { StoreA, StoreB });
    }

    [Fact]
    public async Task Handle_rejects_row_count_above_cap()
    {
        var options = Options.Create(new KpiOptions { MaxReportRows = 3 });
        var handler = Build(user: KpiTestFactory.DrsStaff(), options: options);

        var act = () => handler.Handle(
            new BuildReportQuery(new[] { StoreA, StoreB }, From, To, ReportFormat.Csv),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Handle_empty_accessible_set_returns_empty_file_not_403()
    {
        var renderer = StubRenderer(out var captured);
        var handler = Build(
            user: KpiTestFactory.KobmandWithStores(/* no stores */),
            renderer: renderer);

        await handler.Handle(
            new BuildReportQuery(new[] { StoreA }, From, To, ReportFormat.Csv),
            CancellationToken.None);

        captured.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_uses_title_from_request_or_default()
    {
        var renderer = StubRenderer(out var captured);
        var handler = Build(user: KpiTestFactory.DrsStaff(), renderer: renderer);

        await handler.Handle(
            new BuildReportQuery(new[] { StoreA }, From, To, ReportFormat.Pdf, Title: "Weekly regional report"),
            CancellationToken.None);

        captured.Title.Should().Be("Weekly regional report");
    }

    private static IKpiReportRenderer StubRenderer(out CapturedCall captured)
    {
        var holder = new CapturedCall();
        captured = holder;
        var renderer = Substitute.For<IKpiReportRenderer>();
        renderer.RenderAsync(Arg.Any<ReportData>(), Arg.Any<ReportFormat>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var data = (ReportData)call[0];
                holder.Title = data.Title;
                holder.Rows = data.Rows;
                return Task.FromResult(new RenderedReport(Array.Empty<byte>(), "text/plain", "stub.txt"));
            });
        return renderer;
    }

    private sealed class CapturedCall
    {
        public string Title { get; set; } = string.Empty;
        public IReadOnlyList<ReportRow> Rows { get; set; } = Array.Empty<ReportRow>();
    }

    private static BuildReportQueryHandler Build(
        Vorespant.Application.Ports.IUserContext user,
        Action<IEnumerable<Guid>>? captureAccessible = null,
        IKpiReportRenderer? renderer = null,
        IOptions<KpiOptions>? options = null)
    {
        var snapshots = Substitute.For<IKpiSnapshotRepository>();
        snapshots.QueryAsync("store", Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                if (captureAccessible is not null)
                {
                    captureAccessible((IReadOnlyCollection<Guid>)call[1]);
                }
                return Task.FromResult<IReadOnlyList<KpiSnapshot>>(Array.Empty<KpiSnapshot>());
            });

        var stores = Substitute.For<IKpiStoreDirectory>();
        stores.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));

        var r = renderer ?? Substitute.For<IKpiReportRenderer>();
        if (renderer is null)
        {
            r.RenderAsync(Arg.Any<ReportData>(), Arg.Any<ReportFormat>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(new RenderedReport(Array.Empty<byte>(), "text/plain", "stub.txt")));
        }

        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 04, 21, 8, 0, 0, TimeSpan.Zero));

        return new BuildReportQueryHandler(
            snapshots, stores, r, user, clock,
            options ?? KpiTestFactory.DefaultOptions(),
            KpiTestFactory.Logger<BuildReportQueryHandler>());
    }
}
