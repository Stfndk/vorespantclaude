using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Events;

namespace Vorespant.Notifications.Worker.Processing.Subscribers;

/// <summary>
/// Subscribes to the <c>visit-events</c> topic and fans
/// <see cref="DomainEvents.VisitStateChanged"/> messages out into the inbox + dispatch queue.
/// </summary>
public sealed class VisitEventsSubscriber : TopicSubscriber<DomainEvents.VisitStateChanged>
{
    /// <summary>
    /// Creates a new subscriber bound to the <c>visit-events</c> topic.
    /// </summary>
    public VisitEventsSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger<VisitEventsSubscriber> logger)
        : base(services, config, logger) { }

    /// <inheritdoc />
    protected override string TopicName => "visit-events";
}
