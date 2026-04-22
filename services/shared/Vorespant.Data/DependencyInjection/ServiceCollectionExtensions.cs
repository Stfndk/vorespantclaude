using System.Data;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Vorespant.Data.Repositories;

namespace Vorespant.Data.DependencyInjection;

/// <summary>
/// Registers Vorespant.Data types in a DI container.
/// </summary>
public static class ServiceCollectionExtensions
{
    private static int _dapperConfigured;

    /// <summary>
    /// Registers <see cref="ISqlConnectionFactory"/>, the shared retry
    /// pipeline via <see cref="DapperExtensions"/>, and the aggregate-root
    /// repositories. Must be called exactly once per host.
    /// </summary>
    /// <param name="services">The DI container.</param>
    /// <param name="configuration">The host configuration — SQL connection string + options live here.</param>
    /// <param name="configure">Optional callback to override defaults (application name, timeout, etc.).</param>
    public static IServiceCollection AddVorespantData(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<VorespantDataOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Configure Dapper once per process — idempotent.
        if (Interlocked.Exchange(ref _dapperConfigured, 1) == 0)
        {
            SqlMapper.AddTypeHandler(new DateTimeOffsetHandler());
        }

        var optionsBuilder = services.AddOptions<VorespantDataOptions>();
        optionsBuilder.Bind(configuration.GetSection("VorespantData"));
        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();

        // Repositories are stateless; scoped lifetime aligns with the
        // request / unit-of-work boundary in API services, and is still
        // correct for worker/job scopes that create a scope per message.
        services.AddScoped<StoreRepository>();
        services.AddScoped<VisitRepository>();
        services.AddScoped<UserRepository>();

        services.AddScoped<IRepository<Entities.Store>>(sp => sp.GetRequiredService<StoreRepository>());
        services.AddScoped<IRepository<Entities.Visit>>(sp => sp.GetRequiredService<VisitRepository>());
        services.AddScoped<IRepository<Entities.User>>(sp => sp.GetRequiredService<UserRepository>());

        return services;
    }

    /// <summary>
    /// Forces Dapper to materialise <see cref="DateTimeOffset"/> columns with full
    /// precision when the source column is <c>DATETIMEOFFSET(3)</c>. Without
    /// this handler Dapper's default type map drops the offset for some
    /// edge-case SQL Server versions.
    /// </summary>
    private sealed class DateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
    {
        public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
        {
            parameter.Value = value;
        }

        public override DateTimeOffset Parse(object value) => value switch
        {
            DateTimeOffset dto => dto,
            DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
            _ => throw new DataException($"Cannot convert {value?.GetType().FullName ?? "null"} to DateTimeOffset"),
        };
    }
}
