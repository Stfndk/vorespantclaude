using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Vorespant.Messaging.DependencyInjection;

/// <summary>
/// DI extensions for wiring Vorespant.Messaging into a service host.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Register <see cref="IMessagePublisher"/> plus the outbox dispatcher.
    /// Call this from the API and any service that emits domain events.
    /// </summary>
    /// <param name="services">Target DI container.</param>
    /// <param name="configuration">Host configuration — binds <c>VorespantMessaging</c> section.</param>
    /// <param name="configureOptions">Optional programmatic override hook.</param>
    public static IServiceCollection AddVorespantMessagingPublisher(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<VorespantMessagingOptions>? configureOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var builder = services.AddOptions<VorespantMessagingOptions>()
            .Bind(configuration.GetSection("VorespantMessaging"));

        if (configureOptions is not null)
        {
            builder.Configure(configureOptions);
        }

        services.AddSingleton<IMessagePublisher, ServiceBusPublisher>();

        // Outbox dispatcher runs everywhere a publisher runs — the Redis lease
        // ensures only one replica actually ships at a time.
        services.AddHostedService<OutboxDispatcher>();

        return services;
    }

    /// <summary>
    /// Register the dispatcher + a typed handler. Call once per
    /// <c>(EventType, IMessageHandler&lt;T&gt;)</c> mapping.
    /// </summary>
    /// <typeparam name="THandler">Concrete handler type.</typeparam>
    /// <typeparam name="TPayload">Payload type the handler consumes.</typeparam>
    public static IServiceCollection AddMessageHandler<THandler, TPayload>(this IServiceCollection services)
        where THandler : class, IMessageHandler<TPayload>
        where TPayload : class
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<MessageHandlerRegistry>();
        services.TryAddSingleton<IMessageDispatcher, RegistryDispatcher>();
        services.AddScoped<THandler>();
        services.AddScoped<IMessageHandler<TPayload>, THandler>();

        // Register the EventType → factory mapping. The registry is eagerly
        // populated at DI build time so ServiceBusProcessorHost doesn't pay a
        // reflection cost per message.
        services.AddSingleton<IMessageHandlerRegistration>(sp =>
            new MessageHandlerRegistration<TPayload>(typeof(TPayload).Name));

        return services;
    }
}

/// <summary>
/// Contract used by the registry to populate its dispatch map.
/// </summary>
internal interface IMessageHandlerRegistration
{
    string EventType { get; }
    Type PayloadType { get; }
}

internal sealed class MessageHandlerRegistration<T> : IMessageHandlerRegistration where T : class
{
    public MessageHandlerRegistration(string eventType) { EventType = eventType; }
    public string EventType { get; }
    public Type PayloadType => typeof(T);
}

/// <summary>
/// Immutable lookup of EventType to handler invoker. Built once; dispatcher
/// consults it per message.
/// </summary>
internal sealed class MessageHandlerRegistry
{
    // Concrete Dictionary rather than IReadOnlyDictionary — CA1859 flags the
    // interface here because TryGetValue goes through an interface dispatch on
    // a hot per-message path. The field is private and only read, so exposing
    // the concrete type has no downside.
    private readonly Dictionary<string, Type> _map;

    public MessageHandlerRegistry(IEnumerable<IMessageHandlerRegistration> registrations)
    {
        _map = registrations.ToDictionary(r => r.EventType, r => r.PayloadType, StringComparer.Ordinal);
    }

    public Type? GetPayloadType(string eventType) =>
        _map.TryGetValue(eventType, out var t) ? t : null;
}

/// <summary>
/// Default <see cref="IMessageDispatcher"/>. Resolves a scoped handler per
/// message from the service provider so handlers can inject per-request
/// dependencies (DbContext, UoW, etc.) without the host knowing about them.
/// </summary>
internal sealed class RegistryDispatcher : IMessageDispatcher
{
    private readonly IServiceProvider _root;
    private readonly MessageHandlerRegistry _registry;
    private readonly ILogger<RegistryDispatcher> _log;

    public RegistryDispatcher(
        IServiceProvider root,
        MessageHandlerRegistry registry,
        ILogger<RegistryDispatcher> log)
    {
        _root = root;
        _registry = registry;
        _log = log;
    }

    public MessageHandlerInvoker? Resolve(MessageEnvelope envelope)
    {
        var payloadType = _registry.GetPayloadType(envelope.EventType);
        if (payloadType is null)
        {
            return null;
        }

        return async (env, ct) =>
        {
            // Per-message scope: handlers that depend on Scoped services (a
            // unit-of-work for example) get a fresh instance. Crucial for
            // correctness — a shared scope would leak state between messages.
            await using var scope = _root.CreateAsyncScope();

            var handlerType = typeof(IMessageHandler<>).MakeGenericType(payloadType);
            var handler = scope.ServiceProvider.GetRequiredService(handlerType);

            var payload = typeof(MessageEnvelope)
                .GetMethod(nameof(MessageEnvelope.GetPayload))!
                .MakeGenericMethod(payloadType)
                .Invoke(env, null);

            if (payload is null)
            {
                _log.LogWarning("Null payload for event type {EventType} (messageId={MessageId})",
                    env.EventType, env.MessageId);
                return;
            }

            var handleTask = (Task)handlerType
                .GetMethod(nameof(IMessageHandler<object>.HandleAsync))!
                .Invoke(handler, new[] { payload, env, (object)ct })!;

            await handleTask.ConfigureAwait(false);
        };
    }
}
