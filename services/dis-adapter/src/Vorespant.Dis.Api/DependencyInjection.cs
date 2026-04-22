using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using Vorespant.Data;
using Vorespant.Data.DependencyInjection;
using Vorespant.Dis.Api.Facades.Crm;
using Vorespant.Dis.Api.Facades.Navision;
using Vorespant.Dis.Api.Facades.Tomra;
using Vorespant.Dis.Api.Facades.Zylinc;
using Vorespant.Dis.Application.Audit;
using Vorespant.Dis.Application.Facades;
using Vorespant.Dis.Infrastructure;
using Vorespant.Dis.Infrastructure.Audit;
using Vorespant.Dis.Infrastructure.Http;
using Vorespant.Dis.Infrastructure.Metrics;

namespace Vorespant.Dis.Api;

/// <summary>
/// Wires DIS facade implementations, the audit log writer, and the outbound HTTP
/// stack (OAuth token provider + authenticating handler + resilience pipeline +
/// circuit-state metrics). When <c>Dis:BaseUrl</c> / <c>DIS_BASE_URL</c> is empty
/// the stubs are registered and serve sample data from <c>Stubs.SampleData</c>.
/// </summary>
/// <remarks>
/// <para>
/// Audit log backend selection:
/// <list type="bullet">
/// <item><description>
/// If <c>SQL_CONNECTION</c> is configured, <see cref="SqlDisAuditLog"/> writes to
/// <c>vp.DisAuditLog</c> via <see cref="ISqlConnectionFactory"/>.
/// </description></item>
/// <item><description>
/// Otherwise <see cref="NoopDisAuditLog"/> is used — dev loop stays runnable without a database.
/// </description></item>
/// </list>
/// </para>
/// <para>
/// Telemetry: <see cref="DisMetrics"/> is always registered as a singleton and the
/// <c>Vorespant.Dis</c> meter is attached to the OTel meter provider. The gauge
/// is harmless in stub mode — breaker transitions just never happen.
/// </para>
/// </remarks>
internal static class DependencyInjection
{
    /// <summary>Logical name of the shared outbound HttpClient that the real facades use.</summary>
    public const string FacadeHttpClientName = "dis-facade";

    public static IServiceCollection AddDisFacades(this IServiceCollection services, IConfiguration config)
    {
        // Bind the "Dis" options section once — all downstream registrations read from IOptions<DisOptions>.
        services.Configure<DisOptions>(config.GetSection(DisOptions.SectionName));

        // DIS_BASE_URL wins for back-compat with the env-only stub-mode toggle.
        // Dis:BaseUrl is the new canonical key (bound above) and is also honoured.
        var disBaseUrl = config["DIS_BASE_URL"] ?? config[$"{DisOptions.SectionName}:BaseUrl"];
        var stubMode = string.IsNullOrWhiteSpace(disBaseUrl);

        // Metrics + resilience pipeline factory are always registered — dashboards
        // are still populated (with zeros) in stub mode, which keeps the panels
        // alive and catches accidental de-registrations in lower environments.
        services.AddSingleton<DisMetrics>();
        services.AddSingleton<DisResiliencePipelineFactory>();
        AddDisOpenTelemetryMeter(services);

        if (stubMode)
        {
            services.AddSingleton<INavisionFacade, NavisionStubFacade>();
            services.AddSingleton<ITomraFacade, TomraStubFacade>();
            services.AddSingleton<IZylincFacade, ZylincStubFacade>();
            services.AddSingleton<ICrmFacade, CrmStubFacade>();
        }
        else
        {
            AddRealDisHttpStack(services);

            // TODO (GAP-005): register real HTTP-backed facades wrapped in DisResiliencePipelineFactory.
            // Each facade consumes the named "dis-facade" HttpClient + DisResiliencePipelineFactory.Build("navision") etc.
            throw new InvalidOperationException(
                "DIS_BASE_URL is set but real facade clients are not implemented yet (GAP-005). " +
                "The HTTP + OAuth stack is wired; facades need to be added before this branch ships. " +
                "Unset DIS_BASE_URL to run in stub mode.");
        }

        AddDisAuditLog(services, config);

        return services;
    }

    /// <summary>
    /// Registers the audit log writer. SQL-backed when <c>SQL_CONNECTION</c> is configured,
    /// otherwise a no-op that keeps the dev loop runnable.
    /// </summary>
    private static void AddDisAuditLog(IServiceCollection services, IConfiguration config)
    {
        var sqlConnection = config["SQL_CONNECTION"];
        var hasSql = !string.IsNullOrWhiteSpace(sqlConnection);

        if (hasSql)
        {
            // Reuse the main API's connection factory + AAD token cache — one source of truth
            // for SQL auth across the two services.
            services.AddVorespantData(config);
            services.AddSingleton<IDisAuditLog, SqlDisAuditLog>();
        }
        else
        {
            services.AddSingleton<IDisAuditLog, NoopDisAuditLog>();
        }
    }

    /// <summary>
    /// Registers the named HttpClients, OAuth token provider, and the authenticating
    /// delegating handler used by the real DIS facades.
    /// </summary>
    /// <remarks>
    /// The token client must be a separate named client — it calls the OAuth endpoint
    /// directly, without the authenticating handler (which would cause infinite recursion).
    /// </remarks>
    private static void AddRealDisHttpStack(IServiceCollection services)
    {
        // Transient: the handler holds no state of its own, the token provider is singleton.
        services.AddTransient<DisAuthenticatingHandler>();
        services.AddSingleton<IDisOAuthTokenProvider, DisOAuthTokenProvider>();

        // Token client — no authenticating handler (token client doesn't need a token).
        services.AddHttpClient(DisOAuthTokenProvider.TokenHttpClientName, (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<DisOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds);
        });

        // Facade client — BaseUrl + auth header + correlation stamping applied via the handler.
        services.AddHttpClient(FacadeHttpClientName, (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<DisOptions>>().Value;
            client.BaseAddress = new Uri(opts.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(opts.RequestTimeoutSeconds);
        })
        .AddHttpMessageHandler<DisAuthenticatingHandler>();
    }

    /// <summary>
    /// Attaches the <see cref="DisMetrics.MeterName"/> meter to the OTel meter
    /// provider built by <c>AddVorespantTelemetry</c>. Safe to call even when
    /// telemetry is disabled — <c>ConfigureOpenTelemetryMeterProvider</c> is a
    /// no-op if no <c>AddOpenTelemetry</c> call ever ran.
    /// </summary>
    private static void AddDisOpenTelemetryMeter(IServiceCollection services)
    {
        services.ConfigureOpenTelemetryMeterProvider(meterProvider =>
        {
            meterProvider.AddMeter(DisMetrics.MeterName);
        });
    }
}
