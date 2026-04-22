using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Events;

namespace Vorespant.Notifications.Worker.Processing.Subscribers;

/// <summary>
/// Subscribes to the <c>servicecase-events</c> topic and fans
/// <see cref="DomainEvents.ServiceCaseStateChanged"/> messages out into the inbox + dispatch queue.
/// P1 incidents additionally notify DRS Servicedesk (via the <c>IncludeDrsStaff</c> flag in the
/// category map).
/// </summary>
public sealed class ServiceCaseEventsSubscriber : TopicSubscriber<DomainEvents.ServiceCaseStateChanged>
{
    /// <summary>
    /// Creates a new subscriber bound to the <c>servicecase-events</c> topic.
    /// </summary>
    public ServiceCaseEventsSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger<ServiceCaseEventsSubscriber> logger)
        : base(services, config, logger) { }

    /// <inheritdoc />
    protected override string TopicName => "servicecase-events";
}
