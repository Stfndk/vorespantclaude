using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Vorespant.Common;

namespace Vorespant.Observability;

/// <summary>
/// One-call observability wiring for every Vores Pant backend service.
///
/// Exposes two extensions with identical behaviour:
///   <c>IHostApplicationBuilder.AddVorespantTelemetry(serviceName)</c> — works for
///   <c>WebApplicationBuilder</c> (API, DIS adapter) and
///   <c>HostApplicationBuilder</c> (notifications-worker, jobs).
///
/// The stack configured in one call:
///   - <b>Serilog</b> host logger — compact JSON to console, and to Application
///     Insights when <c>APPLICATIONINSIGHTS_CONNECTION_STRING</c> is present.
///   - <b>PiiFilter</b> enricher (redacts emails, Danish phones, CPR numbers)
///     and <b>CorrelationEnricher</b> (CorrelationId, UserId hash, StoreId, ...).
///   - Environment enrichers — MachineName, Application, Version (GIT_SHA).
///   - <b>OpenTelemetry</b> traces + metrics via the Azure Monitor exporter, with
///     HTTP / SQL / Redis client instrumentation bolted on.
///   - <see cref="ICorrelationAccessor"/> registered as a singleton.
///
/// Designed so a service's <c>Program.cs</c> reduces to a single line — no drift
/// between services, no copy-pasted Serilog recipes.
/// </summary>
public static class TelemetryExtensions
{
    /// <summary>
    /// Wires Serilog + OpenTelemetry + correlation into the host.
    /// </summary>
    /// <param name="builder">The host builder (web or generic).</param>
    /// <param name="serviceName">
    /// Canonical service name — stamped as the <c>Application</c> log property and
    /// as OpenTelemetry's <c>service.name</c> resource attribute. Keep it stable
    /// (e.g. <c>"vorespant-api"</c>, <c>"vorespant-dis-adapter"</c>) so dashboards
    /// and alerts don't silently miss data after a rename.
    /// </param>
    /// <returns>The same builder, for chaining.</returns>
    public static IHostApplicationBuilder AddVorespantTelemetry(
        this IHostApplicationBuilder builder,
        string serviceName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            throw new ArgumentException("Service name is required.", nameof(serviceName));
        }

        var config = builder.Configuration;
        var appInsightsConn = ReadAppInsightsConnectionString(config);

        // ---- Correlation accessor — every service registers the same singleton.
        builder.Services.AddSingleton<ICorrelationAccessor, AsyncLocalCorrelationAccessor>();

        // ---- Serilog. We replace the built-in logging provider wholesale so there
        // is exactly one log pipeline in the process (no duplicated AI events).
        builder.Services.AddSerilog((sp, cfg) =>
        {
            cfg.ReadFrom.Configuration(config)
                .ReadFrom.Services(sp)
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .Enrich.WithMachineName()
                .Enrich.WithEnvironmentName()
                .Enrich.WithProperty("Application", serviceName)
                .Enrich.WithProperty("Version", ResolveVersion())
                .Enrich.With(new PiiFilter())
                .Enrich.With(new CorrelationEnricher(sp.GetRequiredService<ICorrelationAccessor>()))
                .WriteTo.Console(new CompactJsonFormatter());

            if (!string.IsNullOrWhiteSpace(appInsightsConn))
            {
                // The Serilog AI sink coexists with OpenTelemetry: OTel carries
                // request/dependency/trace telemetry, Serilog carries structured
                // log events with our enrichers still attached. Both surface in
                // the same App Insights workspace so Kusto joins them trivially.
                // Serilog.Sinks.ApplicationInsights 4.x removed the static
                // `TelemetryConverter.Traces` accessor. Instantiate the concrete
                // trace converter directly — behaviour is identical.
                cfg.WriteTo.ApplicationInsights(
                    new Microsoft.ApplicationInsights.Extensibility.TelemetryConfiguration
                    {
                        ConnectionString = appInsightsConn,
                    },
                    new Serilog.Sinks.ApplicationInsights.TelemetryConverters.TraceTelemetryConverter());
            }
        });

        // ---- OpenTelemetry + Azure Monitor exporter.
        if (!string.IsNullOrWhiteSpace(appInsightsConn))
        {
            var otel = builder.Services.AddOpenTelemetry()
                .ConfigureResource(r => r.AddService(serviceName, serviceVersion: ResolveVersion()))
                .UseAzureMonitor(o => o.ConnectionString = appInsightsConn);

            // UseAzureMonitor wires AspNetCore + HttpClient. We add SQL + Redis
            // manually — the Azure Monitor distro doesn't pull those in by default.
            otel.WithTracing(tp => tp
                .AddSqlClientInstrumentation(o =>
                {
                    o.SetDbStatementForText = false;  // never emit raw SQL — PII risk
                    o.RecordException = true;
                })
                .AddRedisInstrumentation());
        }

        return builder;
    }

    /// <summary>
    /// Reads the Application Insights connection string from configuration, handling
    /// both the Azure-convention uppercase key (<c>APPLICATIONINSIGHTS_CONNECTION_STRING</c>)
    /// and the PascalCase binding (<c>ApplicationInsights:ConnectionString</c>).
    /// </summary>
    /// <returns>The connection string, or null when telemetry should stay disabled.</returns>
    /// <remarks>
    /// Local-dev and unit-test environments intentionally leave this unset — the
    /// service still boots, just with console-only Serilog and no OTel exporter.
    /// </remarks>
    private static string? ReadAppInsightsConnectionString(IConfiguration config) =>
        config["APPLICATIONINSIGHTS_CONNECTION_STRING"]
        ?? config["ApplicationInsights:ConnectionString"]
        ?? config.GetConnectionString("ApplicationInsights");

    /// <summary>
    /// Resolves the application version stamped on every log event and OTel span.
    /// Prefers the Git SHA injected at container build time; falls back to the
    /// managed assembly informational version, then to <c>"local"</c> so dev loops
    /// always produce a non-empty value.
    /// </summary>
    private static string ResolveVersion()
    {
        var gitSha = Environment.GetEnvironmentVariable("GIT_SHA");
        if (!string.IsNullOrWhiteSpace(gitSha))
        {
            return gitSha;
        }

        var asmVersion = typeof(TelemetryExtensions).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion;

        return !string.IsNullOrWhiteSpace(asmVersion) ? asmVersion : "local";
    }
}
