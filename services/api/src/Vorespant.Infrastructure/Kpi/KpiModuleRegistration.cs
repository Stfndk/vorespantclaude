using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Kpi;
using Vorespant.Application.Kpi.Ports;

namespace Vorespant.Infrastructure.Kpi;

/// <summary>
/// DI registration for the KPI &amp; Insights module — wires the Dapper read
/// adapters and the CSV/XLSX/PDF report renderer behind the Application-layer
/// ports, and binds <see cref="KpiOptions"/> from the <c>"Kpi"</c> config section.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IKpiReportRenderer"/> is a <em>singleton</em> because the renderer
/// owns a process-wide <see cref="System.Threading.SemaphoreSlim"/> that caps
/// concurrent PDF rendering (QuestPDF is CPU-bound and memory-heavy). Making it
/// scoped would create a fresh gate per request and defeat the cap.
/// </para>
/// <para>
/// The two Dapper adapters are <em>scoped</em> because they take a scoped
/// <c>ISqlConnectionFactory</c> that holds the per-request AAD access token.
/// </para>
/// </remarks>
public static class KpiModuleRegistration
{
    /// <summary>Register the KPI module dependencies into the container.</summary>
    public static IServiceCollection AddKpiModule(this IServiceCollection services)
    {
        services.AddScoped<IKpiSnapshotRepository, DapperKpiSnapshotRepository>();
        services.AddScoped<IKpiStoreDirectory, DapperKpiStoreDirectory>();

        // Singleton — owns a SemaphoreSlim that caps concurrent PDF renders.
        services.AddSingleton<IKpiReportRenderer, KpiReportRenderer>();

        services.AddOptions<KpiOptions>()
            .BindConfiguration(KpiOptions.SectionName)
            .ValidateDataAnnotations();

        return services;
    }
}
