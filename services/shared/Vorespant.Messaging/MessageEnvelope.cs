using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vorespant.Messaging;

/// <summary>
/// The on-the-wire shape of every Vores Pant message. Consumers deserialise
/// the envelope first, then call <see cref="GetPayload{T}"/> to materialise
/// the typed body. Keeping payload as <see cref="JsonElement"/> on the envelope
/// means a subscriber that only cares about a subset of event types can skim
/// headers without paying the cost of deserialising unrelated payloads.
/// </summary>
/// <param name="MessageId">
/// Unique per-event GUID used for Service Bus duplicate detection and for the
/// Redis consumer-side dedup guard. The publisher MUST set this to a
/// deterministic value for events produced by the outbox (the outbox row id
/// hashed to a GUID) — otherwise a retried row would produce two different
/// MessageIds and bypass duplicate detection.
/// </param>
/// <param name="EventType">
/// Stable CLR type name — e.g. <c>VisitCreated</c>. Consumers dispatch on this
/// field, not on the .NET assembly type, so handler code can ship independently
/// of publisher code.
/// </param>
/// <param name="OccurredAt">
/// Business-event timestamp captured at the producer. Distinct from the
/// Service Bus enqueued time because a retried outbox row has an OccurredAt
/// from the original transaction, not from the moment Service Bus accepted it.
/// </param>
/// <param name="CorrelationId">
/// Flows through every log line + downstream request for a given workflow.
/// Mirrors the ambient <c>CorrelationContext.CorrelationId</c>.
/// </param>
/// <param name="Producer">
/// Service short-name of the producer — e.g. <c>vorespant-api</c>. Useful when
/// debugging a fan-out handler to know where an event originated.
/// </param>
/// <param name="Payload">
/// The raw typed body as JSON. Access via <see cref="GetPayload{T}"/>.
/// </param>
public sealed record MessageEnvelope(
    [property: JsonPropertyName("messageId")]    string MessageId,
    [property: JsonPropertyName("eventType")]    string EventType,
    [property: JsonPropertyName("occurredAt")]   DateTimeOffset OccurredAt,
    [property: JsonPropertyName("correlationId")] string CorrelationId,
    [property: JsonPropertyName("producer")]     string Producer,
    [property: JsonPropertyName("payload")]      JsonElement Payload)
{
    /// <summary>
    /// Serialise the envelope using the web-default JSON contract. Kept as a
    /// static helper so tests and the outbox row builder can share exactly the
    /// same serialisation rules used by the publisher.
    /// </summary>
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Deserialise the payload into the consumer's concrete type. Returns
    /// <see langword="null"/> when the payload element is <see cref="JsonValueKind.Null"/>
    /// or <see cref="JsonValueKind.Undefined"/>.
    /// </summary>
    public T? GetPayload<T>() where T : class
    {
        if (Payload.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }
        return Payload.Deserialize<T>(SerializerOptions);
    }
}
