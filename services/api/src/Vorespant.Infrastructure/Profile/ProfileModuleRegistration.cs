using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Profile.Ports;

namespace Vorespant.Infrastructure.Profile;

/// <summary>
/// DI wiring for the Profile module. Currently just the user-profile
/// repository; the <c>IUnitOfWork</c> is shared from the Visits module and
/// registered there.
/// </summary>
public static class ProfileModuleRegistration
{
    /// <summary>Register the Profile module's infrastructure dependencies.</summary>
    public static IServiceCollection AddProfileModule(this IServiceCollection services)
    {
        services.AddScoped<IUserProfileRepository, DapperUserProfileRepository>();
        return services;
    }
}
