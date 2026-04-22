namespace Vorespant.Messaging;

/// <summary>
/// Configuration bound from the <c>VorespantMessaging</c> configuration section.
/// Everything here is safe-by-default — the only value that has to be supplied
/// at deploy time is <see cref="FullyQualifiedNamespace"/> (via
/// <c>SERVICEBUS_FQDN</c> when running on Managed Identity) or a connection
/// string under <see cref="ConnectionStringKey"/> (local dev only).
/// </summary>
public sealed class VorespantMessagingOptions
{
    /// <summary>
    /// Configuration key that, if set, carries a Service Bus connection string.
    /// Only used on a developer workstation where MI is not available — Azure
    /// deployments leave this empty and rely on <see cref="FullyQualifiedNamespace"/>
    /// plus <c>DefaultAzureCredential</c>.
    /// </summary>
    public string ConnectionStringKey { get; init; } = "SERVICEBUS_CONNECTION";

    /// <summary>
    /// Configuration key for the Service Bus namespace FQDN — e.g.
    /// <c>sb-vorespant-prod-we.servicebus.windows.net</c>. Read when
    /// <see cref="ConnectionStringKey"/> is empty.
    /// </summary>
    public string FullyQualifiedNamespaceKey { get; init; } = "SERVICEBUS_FQDN";

    /// <summary>
    /// Token scope used by <c>DefaultAzureCredential</c> when authenticating to
    /// Service Bus. The Azure SDK normally handles this implicitly — surfaced
    /// only so tests and local diagnostics can override it.
    /// </summary>
    public string TokenScope { get; init; } = "https://servicebus.azure.net/.default";

    /// <summary>
    /// How long a dedup entry lives in Redis. Must be greater than the widest
    /// expected re-delivery window (Service Bus TTL is 14d; we dedup on the
    /// last hour because duplicates should only appear via a near-term abandon
    /// or network blip, not a 14-day re-drive). See OutboxDispatcher for the
    /// publisher-side dedup guarantee.
    /// </summary>
    public TimeSpan DedupWindow { get; init; } = TimeSpan.FromHours(1);

    /// <summary>
    /// Interval between OutboxDispatcher polls. 2 seconds matches the task
    /// spec's &lt; 2s p95 end-to-end latency goal; each poll is a cheap indexed
    /// read so the load cost is negligible.
    /// </summary>
    public TimeSpan OutboxPollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Max rows fetched per outbox poll. Keeps the publish batch bounded so a
    /// large backlog after a Service Bus outage doesn't produce a single
    /// many-minute publish stream.
    /// </summary>
    public int OutboxBatchSize { get; init; } = 50;

    /// <summary>
    /// Lease duration for the OutboxDispatcher distributed lock (Redis SET NX).
    /// Must be longer than <see cref="OutboxPollInterval"/> + a full batch
    /// publish, but short enough that a crashed dispatcher is replaced quickly.
    /// </summary>
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The logical name of this service — stamped into the envelope
    /// <c>producer</c> field and used to namespace the dispatcher lock.
    /// </summary>
    public string ServiceName { get; init; } = "vorespant-service";
}
