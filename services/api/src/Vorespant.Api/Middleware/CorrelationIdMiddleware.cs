using Serilog.Context;
using Vorespant.Common;

namespace Vorespant.Api.Middleware;

/// <summary>
/// Ensures every request has a correlation id (header <c>X-Correlation-ID</c> or generated)
/// and publishes it into the ambient <see cref="ICorrelationAccessor"/> + Serilog scope.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    private const string Header = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext ctx, ICorrelationAccessor correlation)
    {
        var id = ctx.Request.Headers.TryGetValue(Header, out var v) && !string.IsNullOrWhiteSpace(v)
            ? v.ToString()
            : Guid.NewGuid().ToString("N");

        ctx.Response.Headers[Header] = id;

        var storeId = ctx.User.FindFirst("store_id")?.Value;
        var persona = ctx.User.FindFirst("persona")?.Value;
        var userId = ctx.User.FindFirst("oid")?.Value ?? ctx.User.FindFirst("sub")?.Value;

        correlation.SetContext(new CorrelationContext
        {
            CorrelationId = id,
            UserId = userId,
            StoreId = storeId,
            Persona = persona,
            Version = Environment.GetEnvironmentVariable("GIT_SHA") ?? "local",
        });

        using (LogContext.PushProperty("CorrelationId", id))
        using (LogContext.PushProperty("UserId", userId))
        using (LogContext.PushProperty("StoreId", storeId))
        using (LogContext.PushProperty("Persona", persona))
        {
            await next(ctx);
        }
    }
}
