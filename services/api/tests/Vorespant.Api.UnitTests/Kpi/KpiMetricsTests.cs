using FluentAssertions;
using Vorespant.Application.Kpi.Dtos;
using Xunit;

namespace Vorespant.Api.UnitTests.Kpi;

/// <summary>
/// Covers <see cref="KpiMetrics"/> — JSON parsing robustness and element-wise
/// addition (used by every rollup path in the KPI handlers).
/// </summary>
public class KpiMetricsTests
{
    [Fact]
    public void FromJson_null_or_whitespace_returns_empty()
    {
        KpiMetrics.FromJson(null).Should().Be(KpiMetrics.Empty);
        KpiMetrics.FromJson(string.Empty).Should().Be(KpiMetrics.Empty);
        KpiMetrics.FromJson("   ").Should().Be(KpiMetrics.Empty);
    }

    [Fact]
    public void FromJson_malformed_returns_empty_not_throws()
    {
        KpiMetrics.FromJson("{ this is not json").Should().Be(KpiMetrics.Empty);
    }

    [Fact]
    public void FromJson_is_case_insensitive_on_property_names()
    {
        var m = KpiMetrics.FromJson("""{"VisitsCompleted":5,"VISITSAUTOAPPROVED":3,"depositRefundedOre":12345}""");

        m.VisitsCompleted.Should().Be(5);
        m.VisitsAutoApproved.Should().Be(3);
        m.DepositRefundedOre.Should().Be(12345);
    }

    [Fact]
    public void Plus_is_element_wise_across_all_fields()
    {
        var a = new KpiMetrics(
            VisitsCompleted: 1, VisitsAutoApproved: 2, VisitsEscalated: 3, VisitsCancelled: 4,
            RvmAlarmsOpened: 5, RvmResetsSucceeded: 6, RvmResetsFailed: 7,
            ServiceCasesOpened: 8, ServiceCasesResolved: 9,
            DepositReceiptsCount: 10, DepositRefundedOre: 1000, ActiveStaffCount: 11);
        var b = new KpiMetrics(
            VisitsCompleted: 10, VisitsAutoApproved: 20, VisitsEscalated: 30, VisitsCancelled: 40,
            RvmAlarmsOpened: 50, RvmResetsSucceeded: 60, RvmResetsFailed: 70,
            ServiceCasesOpened: 80, ServiceCasesResolved: 90,
            DepositReceiptsCount: 100, DepositRefundedOre: 2000, ActiveStaffCount: 110);

        var sum = a.Plus(b);

        sum.VisitsCompleted.Should().Be(11);
        sum.VisitsAutoApproved.Should().Be(22);
        sum.VisitsEscalated.Should().Be(33);
        sum.VisitsCancelled.Should().Be(44);
        sum.RvmAlarmsOpened.Should().Be(55);
        sum.RvmResetsSucceeded.Should().Be(66);
        sum.RvmResetsFailed.Should().Be(77);
        sum.ServiceCasesOpened.Should().Be(88);
        sum.ServiceCasesResolved.Should().Be(99);
        sum.DepositReceiptsCount.Should().Be(110);
        sum.DepositRefundedOre.Should().Be(3000);
        sum.ActiveStaffCount.Should().Be(121);
    }
}
