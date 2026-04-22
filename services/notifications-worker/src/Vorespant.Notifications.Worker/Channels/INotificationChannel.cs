using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.Channels;

public interface INotificationChannel
{
    string Name { get; }
    Task<ChannelOutcome> SendAsync(NotificationMessage message, CancellationToken ct);
}
