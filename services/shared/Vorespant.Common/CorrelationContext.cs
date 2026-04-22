namespace Vorespant.Common;

/// <summary>
/// Ambient per-request context carrying correlation id, user id, store id, persona, and version.
/// Populated by middleware at the start of every request; read by logging enrichers, outbound HTTP,
/// and message publishers.
/// </summary>
public sealed class CorrelationContext
{
    public string CorrelationId { get; init; } = Guid.NewGuid().ToString("N");
    public string? UserId { get; init; }
    public string? StoreId { get; init; }
    public string? Persona { get; init; }
    public string? Version { get; init; }
}

public interface ICorrelationAccessor
{
    CorrelationContext Current { get; }
    void SetContext(CorrelationContext context);
}

/// <summary>
/// Default <see cref="ICorrelationAccessor"/> backed by <see cref="AsyncLocal{T}"/>
/// so correlation flows across async continuations without plumbing it through every call.
/// </summary>
/// <remarks>
/// Register as a singleton — each request's middleware calls <see cref="SetContext"/> once,
/// and downstream code reads via <see cref="Current"/>. When nothing is set (e.g. during
/// bootstrap logging before the first request) <see cref="Current"/> returns a fresh
/// context with a synthetic correlation id so enrichers never blow up.
/// </remarks>
public sealed class AsyncLocalCorrelationAccessor : ICorrelationAccessor
{
    private static readonly AsyncLocal<CorrelationContext> _current = new();

    public CorrelationContext Current => _current.Value ?? new CorrelationContext();

    public void SetContext(CorrelationContext context) => _current.Value = context;
}
