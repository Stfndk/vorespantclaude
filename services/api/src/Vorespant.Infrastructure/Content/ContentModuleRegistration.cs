using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Content.Ports;

namespace Vorespant.Infrastructure.Content;

/// <summary>
/// DI wiring for the Content module (articles / FAQs / videos).
/// The cache decorator is already registered globally in
/// <c>DependencyInjection.AddInfrastructure</c>; this module only needs the
/// repository binding.
/// </summary>
public static class ContentModuleRegistration
{
    /// <summary>Register the Content module's infrastructure dependencies.</summary>
    public static IServiceCollection AddContentModule(this IServiceCollection services)
    {
        services.AddScoped<IContentRepository, DapperContentRepository>();
        return services;
    }
}
