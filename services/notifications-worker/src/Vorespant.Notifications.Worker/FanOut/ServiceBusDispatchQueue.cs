using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// Service Bus adapter for <see cref="IDispatchQueue"/>. Enqueues messages onto the shared
/// <c>notifications</c> queue, using each message's <see cref="NotificationMessage.NotificationId"/>
/// as the Service Bus <c>MessageId</c> so the queue's native dedup window catches replays.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "Mirrors the IDispatchQueue port name — the suppression on the interface applies here for the same reason.")]
public sealed class ServiceBusDispatchQueue : IDispatchQueue, IAsyncDisposable
{
    private readonly ServiceBusSender _sender;
    private readonly ILogger<ServiceBusDispatchQueue> _logger;

    /// <summary>
    /// Creates a new dispatch queue bound to the supplied <see cref="ServiceBusSender"/>.
    /// The sender must be configured for the <c>notifications</c> queue (or an env-specific
    /// alias). Ownership of the sender passes to this instance — disposal closes the sender.
    /// </summary>
    public ServiceBusDispatchQueue(ServiceBusSender sender, ILogger<ServiceBusDispatchQueue> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task EnqueueAsync(NotificationMessage message, CancellationToken ct)
    {
        var sb = new ServiceBusMessage(BinaryData.FromString(JsonSerializer.Serialize(message)))
        {
            MessageId = message.NotificationId,
            ContentType = "application/json",
            Subject = message.Category,
        };
        try
        {
            await _sender.SendMessageAsync(sb, ct).ConfigureAwait(false);
        }
        catch (ServiceBusException ex) when (ex.Reason == ServiceBusFailureReason.MessagingEntityNotFound)
        {
            _logger.LogError(ex, "Dispatch queue entity not found — check SERVICEBUS_NOTIFICATIONS_QUEUE.");
            throw;
        }
    }

    /// <summary>
    /// Disposes the underlying <see cref="ServiceBusSender"/>.
    /// </summary>
    public async ValueTask DisposeAsync() => await _sender.DisposeAsync().ConfigureAwait(false);
}
