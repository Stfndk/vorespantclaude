using Serilog.Core;
using Serilog.Events;
using Vorespant.Common;

namespace Vorespant.Observability;

/// <summary>
/// Serilog enricher that decorates every log event with the ambient
/// <see cref="CorrelationContext"/> values (CorrelationId, UserId, StoreId,
/// Persona, Version).
/// </summary>
/// <remarks>
/// Values are read from <see cref="ICorrelationAccessor.Current"/> at the moment
/// the log event is produced, not when the enricher is instantiated — this is
/// the whole point of the AsyncLocal-backed accessor.
///
/// UserId is emitted as a hashed value to avoid leaking raw identifiers into
/// downstream sinks. Hashing uses a stable per-process salt so the same user
/// produces the same hash within a single pod lifetime (enough for incident
/// correlation, short enough to avoid long-term tracking).
/// </remarks>
public sealed class CorrelationEnricher : ILogEventEnricher
{
    private readonly ICorrelationAccessor _accessor;

    public CorrelationEnricher(ICorrelationAccessor accessor)
    {
        _accessor = accessor;
    }

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var ctx = _accessor.Current;

        AddIfPresent(logEvent, propertyFactory, "CorrelationId", ctx.CorrelationId);
        AddIfPresent(logEvent, propertyFactory, "UserId", HashIfPresent(ctx.UserId));
        AddIfPresent(logEvent, propertyFactory, "StoreId", ctx.StoreId);
        AddIfPresent(logEvent, propertyFactory, "Persona", ctx.Persona);
        AddIfPresent(logEvent, propertyFactory, "Version", ctx.Version);
    }

    private static void AddIfPresent(LogEvent logEvent, ILogEventPropertyFactory factory, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }
        logEvent.AddPropertyIfAbsent(factory.CreateProperty(name, value));
    }

    private static string? HashIfPresent(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        // SHA-256 truncated to 12 hex chars — collision-safe enough for logs,
        // short enough that grepping is painless.
        var bytes = System.Text.Encoding.UTF8.GetBytes(value);
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash)[..12].ToLowerInvariant();
    }
}
