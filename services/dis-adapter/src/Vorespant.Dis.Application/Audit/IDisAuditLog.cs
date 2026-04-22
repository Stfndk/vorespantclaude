namespace Vorespant.Dis.Application.Audit;

/// <summary>
/// Writes one audit row per outbound DIS call (or every inbound endpoint hit when the adapter is
/// running in stub mode). Consumed by <c>DisAuditMiddleware</c> at the HTTP boundary.
/// </summary>
/// <remarks>
/// The audit table is the contract layer's black box: every call in and out of the adapter is
/// attributable by correlation id, so GAP-005 contract drift can be investigated against a full
/// trail of (upstream, endpoint, status, duration, payload hash) tuples without re-enabling the
/// request body logging that was turned off for PII reasons.
/// </remarks>
public interface IDisAuditLog
{
    /// <summary>
    /// Records a single DIS call outcome. Must be non-throwing — audit failures are logged but must
    /// never surface as a 5xx to the caller.
    /// </summary>
    /// <param name="entry">Describes the call — who, what, how it went, how long it took.</param>
    /// <param name="ct">Cancellation propagated from the HTTP request.</param>
    Task RecordAsync(DisAuditEntry entry, CancellationToken ct = default);
}

/// <summary>
/// One recorded DIS call.
/// </summary>
/// <param name="CorrelationId">End-to-end correlation id — matches <c>X-Correlation-ID</c> on the HTTP side.</param>
/// <param name="Upstream">Which upstream was contacted (<c>navision</c>, <c>tomra</c>, <c>zylinc</c>, <c>crm</c>) or <c>stub</c> when running offline.</param>
/// <param name="Operation">HTTP method + path, e.g. <c>GET /navision/chains</c>.</param>
/// <param name="StatusCode">HTTP status the adapter returned to its caller.</param>
/// <param name="Duration">Wall-clock duration of the handler.</param>
/// <param name="PayloadHash">
/// SHA-256 hash (lowercase hex, first 16 bytes) of the request payload. Populated only when the
/// request body is a JSON command; null for idempotent GETs. The hash — not the body — is kept so
/// audit records stay PII-free.
/// </param>
/// <param name="ErrorType">Short type name of the thrown exception, or null on success.</param>
/// <param name="OccurredAt">Wall-clock timestamp the entry was produced.</param>
public sealed record DisAuditEntry(
    string CorrelationId,
    string Upstream,
    string Operation,
    int StatusCode,
    TimeSpan Duration,
    string? PayloadHash,
    string? ErrorType,
    DateTimeOffset OccurredAt
);
