using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Rvm;
using Vorespant.Application.Rvm.Ports;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// DI registration for the RVM module — wires Dapper adapters behind the
/// Application-layer ports and binds the GAP-003 quota options.
/// </summary>
public static class RvmModuleRegistration
{
    /// <summary>Register the RVM module dependencies into the container.</summary>
    public static IServiceCollection AddRvmModule(this IServiceCollection services)
    {
        services.AddScoped<IRvmAlarmRepository, DapperRvmAlarmRepository>();
        services.AddScoped<IRvmResetRepository, DapperRvmResetRepository>();
        services.AddScoped<IServiceCaseRepository, DapperServiceCaseRepository>();
        services.AddScoped<IServiceCaseAttachmentRepository, DapperServiceCaseAttachmentRepository>();

        // DIS adapter — stub until COMP-007 delivers the HTTP-backed implementation.
        services.AddScoped<IDisAdapter, StubDisAdapter>();

        services.AddOptions<RvmQuotaOptions>()
            .BindConfiguration("Rvm:Quota")
            .ValidateDataAnnotations();

        return services;
    }
}
