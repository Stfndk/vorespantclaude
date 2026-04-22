using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vorespant.Cache;
using Vorespant.Common;

namespace Vorespant.Messaging;

/// <summary>
/// Handles a typed payload extracted from a <see cref="MessageEnvelope"/>.
/// Registered via DI and dispatched to by <see cref="ServiceBusProcessorHost"/>
/// based on <see cref="MessageEnvelope.EventType"/>.
/// </summary>
/// <typeparam name="T">The payload type the handler expects.</typeparam>
public interface IMessageHandler<in T> where T : class
{
    /// <summary>
    /// Handle a single message. Implementations MUST be idempotent — the host
    /// guarantees at-least-once delivery, not exactly-once.
    /// </summary>
    /// <param name="payload">Deserialised payload.</param>
    /// <param name="envelope">Full envelope — handlers often log the CorrelationId.</param>
    /// <param name="ct">Cancellation token — cancelled when the host is stopping.</param>
    Task HandleAsync(T payload, MessageEnvelope envelope, CancellationToken ct);
}

/// <summary>
/// A type-erased handler the dispatcher can call without caring about
/// <c>T</c>. Returned by <see cref="IMessageDispatcher.Resolve"/>.
/// </summary>
/// <remarks>
/// Named <c>MessageHandlerInvoker</c> rather than <c>MessageHandlerDelegate</c>
/// because CA1711 forbids the "Delegate" suffix on delegate types — the
/// <c>delegate</c> keyword already conveys the shape.
/// </remarks>
public delegate Task MessageHandlerInvoker(MessageEnvelope envelope, CancellationToken ct);

/// <summary>
/// Resolves a handler delegate for an incoming envelope. Implementations walk
/// DI to find a handler registered for the envelope's
/// <see cref="MessageEnvelope.EventType"/>.
/// </summary>
public interface IMessageDispatcher
{
    /// <summary>
    /// Resolve the handler for a given envelope. Returns <see langword="null"/>
    /// when no handler is registered — subscribers should dead-letter with a
    /// clear reason rather than abandoning (abandons would keep re-delivering
    /// to the same unhandled type).
    /// </summary>
    MessageHandlerInvoker? Resolve(MessageEnvelope envelope);
}

/// <summary>
/// BackgroundService that drives a single <see cref="ServiceBusProcessor"/>
/// over one topic-subscription pair. Consumers register one host per
/// subscription they own.
/// </summary>
/// <remarks>
/// <para>
/// <b>Delivery contract.</b> The host manually completes messages after the
/// handler returns successfully. Non-retriable failures dead-letter with a
/// reason. Transient failures abandon — Service Bus re-delivers up to the
/// subscription's max-delivery-count, then auto-dead-letters.
/// </para>
/// <para>
/// <b>Idempotency guard.</b> Before invoking the handler the host checks a
/// Redis SET NX entry keyed on <c>MessageId</c>. Duplicates (re-delivery after
/// a crash, or same-MessageId re-ship from the outbox) are silently completed
/// without running the handler. Because the cache service bypasses SET NX
/// during a Redis outage, handlers must still be naturally idempotent —
/// Redis de-dup is a hot-path optimisation, not a correctness crutch.
/// </para>
/// </remarks>
public abstract class ServiceBusProcessorHost : BackgroundService
{
    private readonly VorespantMessagingOptions _options;
    private readonly ICacheService _cache;
    private readonly IMessageDispatcher _dispatcher;
    private readonly ILogger<ServiceBusProcessorHost> _log;
    private readonly ICorrelationAccessor _correlation;

    private ServiceBusClient? _client;
    private ServiceBusProcessor? _processor;

    /// <summary>
    /// Target topic name. Supplied by the concrete subclass.
    /// </summary>
    protected abstract string TopicName { get; }

    /// <summary>
    /// Target subscription name. Supplied by the concrete subclass.
    /// </summary>
    protected abstract string SubscriptionName { get; }

    /// <summary>
    /// Max concurrent handler invocations per replica. Defaults to 4 — bump it
    /// for throughput-bound subscriptions; leave it at the default for
    /// handlers that do blocking I/O.
    /// </summary>
    protected virtual int MaxConcurrentCalls => 4;

    /// <summary>
    /// Max parallel message receivers. Raising this increases the number of
    /// AMQP links open to the broker.
    /// </summary>
    protected virtual int PrefetchCount => 10;

    private readonly IConfiguration _configuration;

    protected ServiceBusProcessorHost(
        IConfiguration configuration,
        IOptions<VorespantMessagingOptions> options,
        ICacheService cache,
        IMessageDispatcher dispatcher,
        ICorrelationAccessor correlation,
        ILogger<ServiceBusProcessorHost> log)
    {
        _configuration = configuration;
        _options = options.Value;
        _cache = cache;
        _dispatcher = dispatcher;
        _correlation = correlation;
        _log = log;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _client = BuildClient(_configuration, _options);
        _processor = _client.CreateProcessor(TopicName, SubscriptionName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = MaxConcurrentCalls,
            PrefetchCount = PrefetchCount,
            ReceiveMode = ServiceBusReceiveMode.PeekLock,
        });

        _processor.ProcessMessageAsync += OnMessageAsync;
        _processor.ProcessErrorAsync += OnErrorAsync;

        _log.LogInformation(
            "ServiceBusProcessorHost starting. Topic={Topic} Subscription={Subscription}",
            TopicName, SubscriptionName);

        await _processor.StartProcessingAsync(stoppingToken).ConfigureAwait(false);

        // Wait until shutdown. StopAsync on the host cancels stoppingToken.
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { /* expected on shutdown */ }

        try
        {
            await _processor.StopProcessingAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Processor stop threw during shutdown");
        }

        _log.LogInformation(
            "ServiceBusProcessorHost stopped. Topic={Topic} Subscription={Subscription}",
            TopicName, SubscriptionName);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var ct = args.CancellationToken;
        var raw = args.Message.Body.ToString();

        MessageEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<MessageEnvelope>(raw, MessageEnvelope.SerializerOptions);
        }
        catch (JsonException ex)
        {
            _log.LogError(ex, "Failed to deserialise envelope — dead-lettering. MessageId={MessageId}", args.Message.MessageId);
            await args.DeadLetterMessageAsync(args.Message, "envelope-deserialise-failed", ex.Message, ct).ConfigureAwait(false);
            return;
        }

        if (envelope is null)
        {
            await args.DeadLetterMessageAsync(args.Message, "envelope-null", "Body deserialised to null", ct).ConfigureAwait(false);
            return;
        }

        // Re-hydrate correlation for logs + downstream calls
        _correlation.SetContext(new CorrelationContext { CorrelationId = envelope.CorrelationId });

        using var scope = _log.BeginScope(new Dictionary<string, object>
        {
            ["MessageId"] = envelope.MessageId,
            ["EventType"] = envelope.EventType,
            ["CorrelationId"] = envelope.CorrelationId,
            ["Topic"] = TopicName,
            ["Subscription"] = SubscriptionName,
        });

        // SET NX dedup — cache returns true on first sight OR during Redis outage.
        var dedupKey = _cache.BuildKey($"msg-dedup:{envelope.MessageId}");
        var firstSighting = await _cache.SetIfNotExistsAsync(
            dedupKey,
            "1",
            _options.DedupWindow,
            ct).ConfigureAwait(false);

        if (!firstSighting)
        {
            _log.LogInformation("Duplicate delivery — completing without handler. MessageId={MessageId}", envelope.MessageId);
            await args.CompleteMessageAsync(args.Message, ct).ConfigureAwait(false);
            return;
        }

        var handler = _dispatcher.Resolve(envelope);
        if (handler is null)
        {
            _log.LogWarning("No handler registered for {EventType} — dead-lettering", envelope.EventType);
            await args.DeadLetterMessageAsync(
                args.Message,
                "no-handler",
                $"No IMessageHandler registered for EventType={envelope.EventType}",
                ct).ConfigureAwait(false);
            return;
        }

        try
        {
            await handler(envelope, ct).ConfigureAwait(false);
            await args.CompleteMessageAsync(args.Message, ct).ConfigureAwait(false);
        }
        catch (NonRetriableMessageException nrex)
        {
            _log.LogError(nrex,
                "Non-retriable handler failure — dead-lettering. EventType={EventType} MessageId={MessageId}",
                envelope.EventType, envelope.MessageId);
            await args.DeadLetterMessageAsync(args.Message, nrex.Reason, nrex.Message, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.LogError(ex,
                "Transient handler failure — abandoning for re-delivery. EventType={EventType} MessageId={MessageId}",
                envelope.EventType, envelope.MessageId);
            await args.AbandonMessageAsync(args.Message, cancellationToken: ct).ConfigureAwait(false);
        }
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        _log.LogError(args.Exception,
            "Service Bus processor error. Source={Source} Entity={Entity} Namespace={Namespace}",
            args.ErrorSource, args.EntityPath, args.FullyQualifiedNamespace);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Identical client-build recipe used by <see cref="ServiceBusPublisher"/>
    /// — duplicated here because the host doesn't necessarily resolve the
    /// publisher (subscribe-only services skip it).
    /// </summary>
    private static ServiceBusClient BuildClient(IConfiguration configuration, VorespantMessagingOptions options)
    {
        var connectionString = configuration[options.ConnectionStringKey];
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return new ServiceBusClient(connectionString);
        }

        var fqdn = configuration[options.FullyQualifiedNamespaceKey]
            ?? throw new InvalidOperationException(
                $"Service Bus not configured. Expected either '{options.ConnectionStringKey}' (local dev) or '{options.FullyQualifiedNamespaceKey}' (Azure MI).");

        TokenCredential credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            ExcludeInteractiveBrowserCredential = true,
            ExcludeVisualStudioCodeCredential = true,
            ExcludeVisualStudioCredential = true,
        });

        return new ServiceBusClient(fqdn, credential);
    }

    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (_processor is not null) await _processor.DisposeAsync().ConfigureAwait(false);
        if (_client is not null) await _client.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// Thrown by a handler when processing fails in a way that will never succeed
/// on retry — e.g. invalid payload, referenced entity does not exist. Causes
/// the host to dead-letter the message with <paramref name="reason"/>.
/// </summary>
public sealed class NonRetriableMessageException : Exception
{
    /// <summary>
    /// Short code stamped into the DLQ metadata — visible in portal / az CLI
    /// without cracking open the exception message.
    /// </summary>
    public string Reason { get; }

    public NonRetriableMessageException(string reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    public NonRetriableMessageException(string reason, string message, Exception inner)
        : base(message, inner)
    {
        Reason = reason;
    }
}
