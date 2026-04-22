using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Vorespant.Cache;
using Vorespant.Common;
using Vorespant.Data;
using Vorespant.Messaging;
using Vorespant.Storage;

namespace Vorespant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Shared infra
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ICorrelationAccessor, AsyncLocalCorrelationAccessor>();

        // Data
        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();

        // Cache
        var redis = configuration.GetValue<string>("REDIS_CONNECTION");
        if (!string.IsNullOrWhiteSpace(redis))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));
            services.AddSingleton<ICacheService, RedisCacheService>();
        }
        else
        {
            services.AddSingleton<ICacheService, NullCacheService>();
        }

        // Messaging
        services.AddSingleton<IMessagePublisher, ServiceBusPublisher>();

        // Storage — binds Storage:* options + wires BlobService as IBlobService.
        services.AddVorespantStorage(configuration);

        return services;
    }
}
