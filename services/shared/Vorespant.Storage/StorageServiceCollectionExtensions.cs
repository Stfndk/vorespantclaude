using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Vorespant.Storage;

/// <summary>
/// DI extension for wiring <see cref="IBlobService"/> with bound
/// <see cref="StorageOptions"/>. Call from a service's composition root.
/// </summary>
public static class StorageServiceCollectionExtensions
{
    /// <summary>
    /// Register <see cref="IBlobService"/> as a singleton, bind
    /// <see cref="StorageOptions"/> from the <c>Storage</c> configuration section,
    /// and apply env-var overrides for the common account/connection keys so
    /// Bicep secret references flow through without a dedicated config block.
    /// </summary>
    public static IServiceCollection AddVorespantStorage(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .PostConfigure(options =>
            {
                // Env-var overrides mirror the conventions used elsewhere in the
                // stack (SQL_CONNECTION, REDIS_CONNECTION, ...). Only apply if
                // the bound section didn't already set the value.
                if (string.IsNullOrWhiteSpace(options.AccountName))
                {
                    var envAccount = configuration.GetValue<string>("STORAGE_ACCOUNT");
                    if (!string.IsNullOrWhiteSpace(envAccount))
                    {
                        typeof(StorageOptions).GetProperty(nameof(StorageOptions.AccountName))!
                            .SetValue(options, envAccount);
                    }
                }
                if (string.IsNullOrWhiteSpace(options.ConnectionString))
                {
                    var envConn = configuration.GetValue<string>("STORAGE_CONNECTION");
                    if (!string.IsNullOrWhiteSpace(envConn))
                    {
                        typeof(StorageOptions).GetProperty(nameof(StorageOptions.ConnectionString))!
                            .SetValue(options, envConn);
                    }
                }
            })
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.AccountName) || !string.IsNullOrWhiteSpace(options.ConnectionString),
                "Storage configuration is incomplete: set Storage:AccountName (production) or Storage:ConnectionString (local dev).")
            .ValidateOnStart();

        services.AddSingleton<IBlobService, BlobService>();
        return services;
    }
}
