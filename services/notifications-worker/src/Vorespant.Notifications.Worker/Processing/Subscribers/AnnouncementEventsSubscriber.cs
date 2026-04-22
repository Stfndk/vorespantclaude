using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Events;

namespace Vorespant.Notifications.Worker.Processing.Subscribers;

/// <summary>
/// Subscribes to the <c>announcement-events</c> topic and fans
/// <see cref="DomainEvents.AnnouncementPublished"/> messages out to every user whose role token
/// matches the announcement's audience filter.
/// </summary>
public sealed class AnnouncementEventsSubscriber : TopicSubscriber<DomainEvents.AnnouncementPublished>
{
    /// <summary>
    /// Creates a new subscriber bound to the <c>announcement-events</c> topic.
    /// </summary>
    public AnnouncementEventsSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger<AnnouncementEventsSubscriber> logger)
        : base(services, config, logger) { }

    /// <inheritdoc />
    protected override string TopicName => "announcement-events";
}
