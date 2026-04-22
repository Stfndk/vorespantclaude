using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using Serilog;
using Serilog.Formatting.Compact;
using Vorespant.Common;
using Vorespant.Jobs;
using Vorespant.Jobs.Jobs;
using Vorespant.Observability;

// -----------------------------------------------------------------------------
// Vorespant.Jobs — single container that dispatches to one of the IJob
// implementations based on the JOB_NAME environment variable. Deployed as
// Azure Container App Jobs with schedule cron triggers.
//
// Contract:
//   Exit 0 — job ran to completion successfully
//   Exit 1 — job threw, timed out, or was aborted by host shutdown
//   Exit 2 — JOB_NAME missing or unknown (misconfiguration, non-retryable)
// -----------------------------------------------------------------------------

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new CompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    // Serilog + OpenTelemetry + Azure Monitor + ICorrelationAccessor singleton.
    builder.AddVorespantTelemetry("vorespant-jobs");

    // Bind Jobs:* configuration (default 30-min timeout, per-job overrides).
    builder.Services.Configure<JobOptions>(builder.Configuration.GetSection(JobOptions.SectionName));

    builder.Services.AddSingleton<IClock, SystemClock>();

    // Metrics: one Meter, one counter, one histogram — wire the meter into OTel so
    // jobs_runs_total + jobs_duration_ms reach Application Insights.
    builder.Services.AddSingleton<JobMetrics>();
    builder.Services.ConfigureOpenTelemetryMeterProvider(meterProvider =>
    {
        meterProvider.AddMeter(JobMetrics.MeterName);
    });

    // Job catalogue — each implementation is picked by JOB_NAME at runtime.
    builder.Services.AddSingleton<IJob, MasterDataSyncJob>();
    builder.Services.AddSingleton<IJob, KpiAggregateJob>();
    builder.Services.AddSingleton<IJob, RetentionSweepJob>();
    builder.Services.AddSingleton<IJob, DisDriftCheckJob>();

    builder.Services.AddSingleton<JobRunner>();

    var host = builder.Build();

    var runner = host.Services.GetRequiredService<JobRunner>();
    var jobName = Environment.GetEnvironmentVariable("JOB_NAME");

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        // First Ctrl+C cancels cooperatively; a second one lets the runtime tear us down.
        if (!cts.IsCancellationRequested)
        {
            e.Cancel = true;
            cts.Cancel();
        }
    };

    var exitCode = await runner.RunAsync(jobName, cts.Token).ConfigureAwait(false);
    Environment.Exit(exitCode);
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // Anything that slips past JobRunner (e.g. DI graph failure at host.Build())
    // lands here — still exit non-zero so ACA Jobs records a failure.
    Log.Fatal(ex, "Jobs host terminated unexpectedly during bootstrap");
    Environment.Exit(JobRunner.ExitFailure);
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Declared partial so integration + unit tests can reference the entry-point assembly
/// via <c>public partial class Program;</c> without changing the top-level statements.
/// </summary>
public partial class Program;
