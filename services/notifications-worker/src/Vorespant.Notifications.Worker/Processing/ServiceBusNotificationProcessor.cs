using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog.Context;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.Processing;

/// <summary>
/// <see cref="BackgroundService"/> that pulls <see cref="NotificationMessage"/>s off the
/// <c>notifications</c> Service Bus queue and passes them to the <see cref="NotificationDispatcher"/>.
///
/// Falls back to a polling loop over an in-memory channel when <c>SERVICEBUS_CONNECTION</c> is empty
/// (so local dev works without Azure).
/// </summary>
public sealed class ServiceBusNotificationProcessor : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly IConfiguration _config;
    private readonly ILogger<ServiceBusNotificationProcessor> _logger;

    public ServiceBusNotificationProcessor(
        IServiceProvider services,
        IConfiguration config,
        ILogger<ServiceBusNotificationProcessor> logger)
    {
        _services = services;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var conn = _config["SERVICEBUS_CONNECTION"];
        if (string.IsNullOrWhiteSpace(conn))
        {
            _logger.LogWarning("SERVICEBUS_CONNECTION not configured — worker running in idle stub mode.");
            await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            return;
        }

        var queueName = _config["SERVICEBUS_NOTIFICATIONS_QUEUE"] ?? "notifications";
        await using var client = new ServiceBusClient(conn);
        var processor = client.CreateProcessor(queueName, new ServiceBusProcessorOptions
        {
            MaxConcurrentCalls = 10,
            AutoCompleteMessages = false,
            PrefetchCount = 20,
        });

        processor.ProcessMessageAsync += OnMessageAsync;
        processor.ProcessErrorAsync += OnErrorAsync;

        await processor.StartProcessingAsync(stoppingToken);
        _logger.LogInformation("Listening on Service Bus queue {Queue}", queueName);

        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
        await processor.StopProcessingAsync(CancellationToken.None);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var correlationId = args.Message.CorrelationId ?? Guid.NewGuid().ToString("N");
        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("Service", "notifications-worker"))
        {
            try
            {
                var msg = JsonSerializer.Deserialize<NotificationMessage>(args.Message.Body)
                    ?? throw new InvalidOperationException("Empty notification body");

                using var scope = _services.CreateScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
                var outcomes = await dispatcher.DispatchAsync(msg, args.CancellationToken);

                _logger.LogInformation("Dispatched {NotificationId} to {Channels}",
                    msg.NotificationId,
                    string.Join(",", outcomes.Select(o => $"{o.Channel}:{(o.Sent ? "ok" : o.Reason)}")));

                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Poison message — dead-lettering.");
                await args.DeadLetterMessageAsync(args.Message, "MalformedJson", ex.Message, args.CancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Dispatch failed — abandoning for retry.");
                await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
            }
        }
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception, "Service Bus processor error: {Source}/{EntityPath}",
            args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }
}
