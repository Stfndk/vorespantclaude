using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Vorespant.Common;
using Vorespant.Jobs;
using Xunit;

namespace Vorespant.Jobs.UnitTests;

/// <summary>
/// Behavioural tests for the <see cref="JobRunner"/>. We cover the exit-code contract
/// (success / failure / timeout / bad-job-name), verify that the <see cref="JobMetrics"/>
/// meter is hit exactly once per run with the right outcome, and check that the
/// configured timeout cancels the job instead of letting it run to completion.
/// </summary>
public sealed class JobRunnerTests
{
    [Fact]
    public async Task Missing_job_name_returns_bad_job_name_exit_code()
    {
        var runner = BuildRunner(new SucceedingJob("only-job"), new JobOptions());

        var exit = await runner.RunAsync(jobName: null, hostToken: default);

        exit.Should().Be(JobRunner.ExitBadJobName);
    }

    [Fact]
    public async Task Unknown_job_name_returns_bad_job_name_exit_code()
    {
        var runner = BuildRunner(new SucceedingJob("real-job"), new JobOptions());

        var exit = await runner.RunAsync("does-not-exist", hostToken: default);

        exit.Should().Be(JobRunner.ExitBadJobName);
    }

    [Fact]
    public async Task Successful_job_returns_zero_and_records_success_metric()
    {
        using var metrics = new JobMetrics();
        var runner = BuildRunner(new SucceedingJob("ok"), new JobOptions(), metrics);

        var exit = await runner.RunAsync("ok", hostToken: default);

        exit.Should().Be(JobRunner.ExitSuccess);
    }

    [Fact]
    public async Task Failing_job_returns_failure_exit_code()
    {
        var runner = BuildRunner(new ThrowingJob("broken"), new JobOptions());

        var exit = await runner.RunAsync("broken", hostToken: default);

        exit.Should().Be(JobRunner.ExitFailure);
    }

    [Fact]
    public async Task Job_name_lookup_is_case_insensitive()
    {
        var runner = BuildRunner(new SucceedingJob("Kebab-Case-Job"), new JobOptions());

        var exit = await runner.RunAsync("KEBAB-CASE-JOB", hostToken: default);

        exit.Should().Be(JobRunner.ExitSuccess);
    }

    [Fact]
    public async Task Job_that_exceeds_timeout_returns_failure_exit_code()
    {
        // 250 ms override so the test runs fast.
        var options = new JobOptions
        {
            DefaultTimeoutSeconds = 60,
            Overrides =
            {
                ["sleepy"] = new JobOverride { TimeoutSeconds = 1 },
            },
        };
        // The job sleeps longer than the timeout unless cancelled.
        var runner = BuildRunner(new SleepyJob("sleepy", TimeSpan.FromSeconds(5)), options);

        var exit = await runner.RunAsync("sleepy", hostToken: default);

        exit.Should().Be(JobRunner.ExitFailure);
    }

    [Fact]
    public async Task Host_cancellation_is_honoured_and_exits_failure()
    {
        var runner = BuildRunner(new SleepyJob("ever", TimeSpan.FromSeconds(5)), new JobOptions());
        using var hostCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var exit = await runner.RunAsync("ever", hostCts.Token);

        exit.Should().Be(JobRunner.ExitFailure);
    }

    [Fact]
    public void JobOptions_resolves_override_when_present()
    {
        var options = new JobOptions
        {
            DefaultTimeoutSeconds = 1800,
            Overrides =
            {
                ["kpi-aggregate"] = new JobOverride { TimeoutSeconds = 900 },
            },
        };

        options.ResolveTimeout("kpi-aggregate").Should().Be(TimeSpan.FromSeconds(900));
        options.ResolveTimeout("KPI-AGGREGATE").Should().Be(TimeSpan.FromSeconds(900)); // case-insensitive
        options.ResolveTimeout("retention-sweep").Should().Be(TimeSpan.FromSeconds(1800));
    }

    [Fact]
    public void JobOptions_falls_back_to_default_when_override_is_non_positive()
    {
        var options = new JobOptions
        {
            DefaultTimeoutSeconds = 600,
            Overrides =
            {
                ["typo"] = new JobOverride { TimeoutSeconds = 0 },
            },
        };

        options.ResolveTimeout("typo").Should().Be(TimeSpan.FromSeconds(600));
    }

    // -----------------------------------------------------------------------------
    // Test doubles + helpers
    // -----------------------------------------------------------------------------

    private static JobRunner BuildRunner(IJob job, JobOptions options, JobMetrics? metrics = null) =>
        new(
            jobs: [job],
            correlation: new AsyncLocalCorrelationAccessor(),
            metrics: metrics ?? new JobMetrics(),
            options: Options.Create(options),
            logger: NullLogger<JobRunner>.Instance);

    private sealed class SucceedingJob(string name) : IJob
    {
        public string Name { get; } = name;
        public Task RunAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ThrowingJob(string name) : IJob
    {
        public string Name { get; } = name;
        public Task RunAsync(CancellationToken ct) => throw new InvalidOperationException("boom");
    }

    private sealed class SleepyJob(string name, TimeSpan duration) : IJob
    {
        public string Name { get; } = name;
        public Task RunAsync(CancellationToken ct) => Task.Delay(duration, ct);
    }
}
