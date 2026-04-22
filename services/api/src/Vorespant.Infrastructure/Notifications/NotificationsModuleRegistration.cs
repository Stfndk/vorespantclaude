using Microsoft.Extensions.DependencyInjection;
using Vorespant.Application.Notifications.Ports;

namespace Vorespant.Infrastructure.Notifications;

/// <summary>
/// DI wiring for the Notifications module. The preferences upsert is served
/// through the shared <c>IUserProfileRepository</c> (same table) — that
/// registration lives in <c>ProfileModuleRegistration</c>.
/// </summary>
public static class NotificationsModuleRegistration
{
    /// <summary>Register the Notifications module's infrastructure dependencies.</summary>
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services)
    {
        services.AddScoped<INotificationInboxRepository, DapperNotificationInboxRepository>();
        return services;
    }
}
