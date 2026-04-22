using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Vorespant.Jobs.Jobs;
using Xunit;

namespace Vorespant.Jobs.UnitTests;

public sealed class JobDispatchTests
{
    [Theory]
    [InlineData("master-data-sync")]
    [InlineData("kpi-aggregate")]
    [InlineData("retention-sweep")]
    [InlineData("dis-drift-check")]
    public async Task Every_job_runs_without_throwing(string jobName)
    {
        IJob job = jobName switch
        {
            "master-data-sync" => new MasterDataSyncJob(NullLogger<MasterDataSyncJob>.Instance),
            "kpi-aggregate"    => new KpiAggregateJob(NullLogger<KpiAggregateJob>.Instance),
            "retention-sweep"  => new RetentionSweepJob(NullLogger<RetentionSweepJob>.Instance),
            "dis-drift-check"  => new DisDriftCheckJob(NullLogger<DisDriftCheckJob>.Instance),
            _ => throw new ArgumentException("unknown"),
        };
        job.Name.Should().Be(jobName);
        await job.RunAsync(CancellationToken.None);
    }
}
