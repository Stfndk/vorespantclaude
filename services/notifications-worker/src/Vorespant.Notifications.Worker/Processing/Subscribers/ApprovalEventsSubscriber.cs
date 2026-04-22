using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Events;

namespace Vorespant.Notifications.Worker.Processing.Subscribers;

/// <summary>
/// Subscribes to the <c>approval-events</c> topic and fans <see cref="DomainEvents.ApprovalDecided"/>
/// messages out into the per-user inbox + per-channel dispatch queue.
/// </summary>
public sealed class ApprovalEventsSubscriber : TopicSubscriber<DomainEvents.ApprovalDecided>
{
    /// <summary>
    /// Creates a new subscriber bound to the <c>approval-events</c> topic.
    /// </summary>
    public ApprovalEventsSubscriber(
        IServiceProvider services,
        IConfiguration config,
        ILogger<ApprovalEventsSubscriber> logger)
        : base(services, config, logger) { }

    /// <inheritdoc />
    protected override string TopicName => "approval-events";
}
