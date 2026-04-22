using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Approvals.Ports;

namespace Vorespant.Infrastructure.Approvals;

/// <summary>
/// DI wiring for the Approvals module (GAP-001 ±10% deposit-deviation
/// approvals + generic købmand-level approval queue).
/// </summary>
public static class ApprovalsModuleRegistration
{
    /// <summary>Register the Approvals module's infrastructure dependencies.</summary>
    public static IServiceCollection AddApprovalsModule(this IServiceCollection services)
    {
        services.AddScoped<IApprovalRepository, DapperApprovalRepository>();
        return services;
    }
}
