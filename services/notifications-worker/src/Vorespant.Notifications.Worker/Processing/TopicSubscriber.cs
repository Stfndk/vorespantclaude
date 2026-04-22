using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog.Context;
using Vorespant.Notifications.Worker.FanOut;

namespace Vorespant.Notifications.Worker.Processing;

/// <summary>
/// Generic <see cref="BackgroundService"/> base for a single Service Bus topic subscription.
/// Each concrete subscriber supplies the topic name, the subscription name, and the typed event
/// shape to deserialise. All the plumbing (processor wiring, correlation scope, exception
/// handling, dead-lettering) lives here so the concrete classes stay a single expression each.
/// </summary>
/// <typeparam name="TEvent">
/// The domain event contract the subscriber deserialises inbound messages into.
/// </typeparam>
public abstract class TopicSubscriber<TEvent> : BackgroundService where TEvent : class
{
    private readonly IServiceProvider _services;
    private readonly IConfiguration _config;
    private readonly ILogger _logger;

    /// <summary>
    /// Creates a new subscriber. Concrete classes supply the topic + subscription names via
    /// the overridden <see cref="TopicName"/> and <see cref="SubscriptionName"/> properties.
    /// </summary>
    protected TopicSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger logger)
    {
        _services = services;
        _config = config;
        _logger = logger;
    }

    /// <summary>The Service Bus topic this subscriber listens on.</summary>
    protected abstract string TopicName { get; }

    /// <summary>The subscription name (scoped to this subscriber, typically <c>notifications-worker</c>).</summary>
    protected virtual string SubscriptionName => "notifications-worker";

    /// <summary>Maximum concurrent messages. Default 10.</summary>
    protected virtual int MaxConcurrentCalls => 10;

    /// <summary>Prefetch count. Default 20.</summary>
    protected virtual int PrefetchCount => 20;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var conn = _config["SERVICEBUS_CONNECTION"];
        if (string.IsNullOrWhiteSpace(conn))
        {
            _logger.LogWarning(
                "SERVICEBUS_CONNECTION not configured — {Subscriber} running in idle stub mode.",
                GetType().Name);
            await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            return;
        }

        await using var client = new ServiceBusClient(conn);
        var processor = client.CreateProcessor(TopicName, SubscriptionName, new ServiceBusProcessorOptions
        {
            MaxConcurrentCalls = MaxConcurrentCalls,
            AutoCompleteMessages = false,
            PrefetchCount = PrefetchCount,
        });

        processor.ProcessMessageAsync += HandleMessageAsync;
        processor.ProcessErrorAsync += HandleErrorAsync;

        await processor.StartProcessingAsync(stoppingToken);
        _logger.LogInformation(
            "{Subscriber} subscribed to {Topic}/{Subscription}",
            GetType().Name, TopicName, SubscriptionName);

        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
        await processor.StopProcessingAsync(CancellationToken.None);
    }

    private async Task HandleMessageAsync(ProcessMessageEventArgs args)
    {
        var correlationId = args.Message.CorrelationId ?? Guid.NewGuid().ToString("N");
        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("Topic", TopicName))
        using (LogContext.PushProperty("MessageId", args.Message.MessageId))
        {
            try
            {
                var evt = JsonSerializer.Deserialize<TEvent>(args.Message.Body)
                    ?? throw new InvalidOperationException($"Empty {typeof(TEvent).Name} body");

                using var scope = _services.CreateScope();
                var fanOut = scope.ServiceProvider.GetRequiredService<IEventFanOutService>();
                await fanOut.FanOutAsync(evt, TopicName, args.Message.MessageId, args.CancellationToken)
                    .ConfigureAwait(false);

                await args.CompleteMessageAsync(args.Message, args.CancellationToken).ConfigureAwait(false);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "{Subscriber}: poison message — dead-lettering.", GetType().Name);
                await args.DeadLetterMessageAsync(args.Message, "MalformedJson", ex.Message, args.CancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ArgumentException ex)
            {
                _logger.LogError(ex, "{Subscriber}: unsupported event payload — dead-lettering.", GetType().Name);
                await args.DeadLetterMessageAsync(args.Message, "UnsupportedEvent", ex.Message, args.CancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Subscriber}: fan-out failed — abandoning for retry.", GetType().Name);
                await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    private Task HandleErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception,
            "{Subscriber} processor error: {Source}/{EntityPath}",
            GetType().Name, args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }
}
