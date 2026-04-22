using Azure.Messaging.ServiceBus;
using Serilog;
using Serilog.Formatting.Compact;
using Vorespant.Common;
using Vorespant.Data;
using Vorespant.Notifications.Worker.Channels;
using Vorespant.Notifications.Worker.Contacts;
using Vorespant.Notifications.Worker.FanOut;
using Vorespant.Notifications.Worker.Inbox;
using Vorespant.Notifications.Worker.Preferences;
using Vorespant.Notifications.Worker.Processing;
using Vorespant.Notifications.Worker.Processing.Subscribers;
using Vorespant.Observability;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new CompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    // Serilog + OpenTelemetry + Azure Monitor + ICorrelationAccessor singleton.
    builder.AddVorespantTelemetry("vorespant-notifications-worker");

    var hasSql = !string.IsNullOrWhiteSpace(builder.Configuration["SQL_CONNECTION"]);

    builder.Services.AddSingleton<IClock, SystemClock>();

    // Preferences service: real SQL-backed resolver when SQL_CONNECTION is configured, else
    // stub for local dev. This is the only place the worker branches on the SQL availability
    // — every other SQL-dependent port (inbox writer, recipient resolver, contact lookups) is
    // wired unconditionally because they only open connections on the hot path, so local dev
    // without a database still boots cleanly.
    if (hasSql)
    {
        builder.Services.AddSingleton<INotificationPreferencesService, DapperNotificationPreferencesService>();
    }
    else
    {
        builder.Services.AddSingleton<INotificationPreferencesService, StubNotificationPreferencesService>();
    }

    // Per-channel senders (push / email / SMS) — consumed by NotificationDispatcher.
    builder.Services.AddSingleton<INotificationChannel, FcmPushSender>();
    builder.Services.AddSingleton<INotificationChannel, AcsEmailSender>();
    builder.Services.AddSingleton<INotificationChannel, AcsSmsSender>();
    builder.Services.AddScoped<NotificationDispatcher>();

    // SQL connection factory — shared with every other .NET service.
    builder.Services.Configure<VorespantDataOptions>(opts =>
    {
        opts.ApplicationName = "vorespant-notifications-worker";
    });
    builder.Services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();

    // Contact lookups used by the channel senders to resolve device tokens + email/phone.
    builder.Services.AddScoped<IDeviceTokenLookup, DapperDeviceTokenLookup>();
    builder.Services.AddScoped<IUserContactLookup, DapperUserContactLookup>();

    // Topic fan-out pipeline: inbox writer + recipient resolver + orchestrator.
    builder.Services.AddScoped<IInboxWriter, DapperInboxWriter>();
    builder.Services.AddScoped<IRecipientResolver, DapperRecipientResolver>();
    builder.Services.AddScoped<IEventFanOutService, EventFanOutService>();

    // Dispatch queue — enqueues per-recipient NotificationMessages onto the shared 'notifications' queue.
    builder.Services.AddSingleton<IDispatchQueue>(sp =>
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger<ServiceBusDispatchQueue>();
        var conn = config["SERVICEBUS_CONNECTION"];
        if (string.IsNullOrWhiteSpace(conn))
        {
            // Local dev / unit tests — no-op queue. The main API will be stubbed separately.
            logger.LogWarning("SERVICEBUS_CONNECTION not configured — dispatch queue running in no-op mode.");
            return new NullDispatchQueue();
        }
        var queueName = config["SERVICEBUS_NOTIFICATIONS_QUEUE"] ?? "notifications";
        var client = new ServiceBusClient(conn);
        var sender = client.CreateSender(queueName);
        return new ServiceBusDispatchQueue(sender, logger);
    });

    // Channel-dispatch consumer (existing) — turns NotificationMessages into per-channel sends.
    builder.Services.AddHostedService<ServiceBusNotificationProcessor>();

    // Topic subscribers — one BackgroundService per topic.
    builder.Services.AddHostedService<ApprovalEventsSubscriber>();
    builder.Services.AddHostedService<VisitEventsSubscriber>();
    builder.Services.AddHostedService<ServiceCaseEventsSubscriber>();
    builder.Services.AddHostedService<RvmEventsSubscriber>();
    builder.Services.AddHostedService<AnnouncementEventsSubscriber>();

    var host = builder.Build();
    Log.Information(
        "Notifications worker starting. ServiceBus={HasSb} SQL={HasSql} FCM={HasFcm} ACS={HasAcs}",
        !string.IsNullOrWhiteSpace(builder.Configuration["SERVICEBUS_CONNECTION"]),
        hasSql,
        !string.IsNullOrWhiteSpace(builder.Configuration["FCM_CREDENTIALS_JSON"]),
        !string.IsNullOrWhiteSpace(builder.Configuration["ACS_CONNECTION"]));
    await host.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Notifications worker terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// No-op dispatch queue for dev environments without a Service Bus connection. Drops messages
/// on the floor and logs at debug. The hosted subscribers keep running (in idle stub mode) and
/// the SB processor for the channels keeps running (in idle stub mode) — the whole worker can
/// start up cleanly without any Azure dependency for developer convenience.
/// </summary>
internal sealed class NullDispatchQueue : IDispatchQueue
{
    public Task EnqueueAsync(Vorespant.Notifications.Worker.Models.NotificationMessage message, CancellationToken ct)
        => Task.CompletedTask;
}
