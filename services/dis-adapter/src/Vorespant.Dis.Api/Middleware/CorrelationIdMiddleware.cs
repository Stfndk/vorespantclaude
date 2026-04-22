using Serilog.Context;
using Vorespant.Common;

namespace Vorespant.Dis.Api.Middleware;

/// <summary>
/// Reads the <c>X-Correlation-ID</c> header (generating one if missing), pushes it into the
/// ambient <see cref="ICorrelationAccessor"/> and the Serilog <see cref="LogContext"/>, and echoes it on the response.
/// </summary>
internal sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-ID";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, ICorrelationAccessor accessor)
    {
        var correlationId = ctx.Request.Headers.TryGetValue(HeaderName, out var v) && !string.IsNullOrWhiteSpace(v)
            ? v.ToString()
            : Guid.NewGuid().ToString("N");

        ctx.Response.Headers[HeaderName] = correlationId;

        accessor.SetContext(new CorrelationContext
        {
            CorrelationId = correlationId,
            UserId = null,
            StoreId = null,
            Persona = "dis-adapter",
            Version = null,
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("Service", "dis-adapter"))
        {
            await _next(ctx);
        }
    }
}
