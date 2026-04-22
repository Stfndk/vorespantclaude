using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Events;

namespace Vorespant.Notifications.Worker.Processing.Subscribers;

/// <summary>
/// Subscribes to the <c>rvm-events</c> topic and fans
/// <see cref="DomainEvents.RvmResetCompleted"/> messages out into the inbox + dispatch queue.
/// Failed resets include DRS staff in the fan-out so the Servicedesk has an authoritative signal.
/// </summary>
public sealed class RvmEventsSubscriber : TopicSubscriber<DomainEvents.RvmResetCompleted>
{
    /// <summary>
    /// Creates a new subscriber bound to the <c>rvm-events</c> topic.
    /// </summary>
    public RvmEventsSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger<RvmEventsSubscriber> logger)
        : base(services, config, logger) { }

    /// <inheritdoc />
    protected override string TopicName => "rvm-events";
}
