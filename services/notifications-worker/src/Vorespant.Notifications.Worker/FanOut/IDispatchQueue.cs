using System.Diagnostics.CodeAnalysis;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// Thin port for putting a per-recipient <see cref="NotificationMessage"/> onto the shared
/// <c>notifications</c> Service Bus queue consumed by <c>ServiceBusNotificationProcessor</c>.
/// Kept separate from the channel senders so the fan-out stage is unit-testable without a live
/// Service Bus — the production adapter enqueues to Service Bus, the test adapter captures to a
/// list for assertions.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "The abstraction wraps an Azure Service Bus queue — 'Queue' is the domain term and renaming to a generic noun would obscure intent. Alternative names ('Sink', 'Channel') collide with other concepts already in the notifications-worker (INotificationChannel).")]
public interface IDispatchQueue
{
    /// <summary>
    /// Enqueues the per-recipient dispatch message for per-channel fan-out.
    /// </summary>
    Task EnqueueAsync(NotificationMessage message, CancellationToken ct);
}
