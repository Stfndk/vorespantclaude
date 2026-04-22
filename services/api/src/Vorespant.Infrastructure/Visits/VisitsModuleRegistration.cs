using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Visits.Ports;
using DataVisitRepository = Vorespant.Data.Repositories.VisitRepository;
using AppVisitRepository = Vorespant.Infrastructure.Visits.VisitRepository;

namespace Vorespant.Infrastructure.Visits;

/// <summary>
/// DI wiring for the Visits module — repositories, capacity rule, holiday
/// calendar, UnitOfWork. Called from <c>ModuleRegistration.AddModules</c>.
/// </summary>
public static class VisitsModuleRegistration
{
    /// <summary>Register the Visits module's dependencies.</summary>
    public static IServiceCollection AddVisitsModule(this IServiceCollection services)
    {
        // Persistence
        services.AddScoped<DataVisitRepository>();
        services.AddScoped<IVisitRepository, AppVisitRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Business rules
        services.AddOptions<VisitCapacityOptions>()
            .BindConfiguration("Visits:Capacity");
        services.AddScoped<IVisitCapacityService, VisitCapacityService>();

        // Calendar / holidays (IMemoryCache is registered by AddMemoryCache in Program.cs)
        services.AddMemoryCache();
        services.AddSingleton<IDanishHolidayService, DanishHolidayService>();

        return services;
    }
}
