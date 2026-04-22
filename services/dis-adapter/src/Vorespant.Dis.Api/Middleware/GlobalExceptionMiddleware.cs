using System.Text.Json;

namespace Vorespant.Dis.Api.Middleware;

/// <summary>
/// Catches unhandled exceptions from facades and maps them to RFC7807 ProblemDetails JSON.
/// Keeps the contract consistent with the main API service.
/// </summary>
internal sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (KeyNotFoundException ex)
        {
            await WriteProblemAsync(ctx, StatusCodes.Status404NotFound, "not_found", ex.Message);
        }
        catch (ArgumentException ex)
        {
            await WriteProblemAsync(ctx, StatusCodes.Status400BadRequest, "bad_request", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception in DIS adapter");
            await WriteProblemAsync(ctx, StatusCodes.Status500InternalServerError, "internal_error",
                "An unexpected error occurred. See logs for CorrelationId.");
        }
    }

    private static async Task WriteProblemAsync(HttpContext ctx, int status, string code, string detail)
    {
        if (ctx.Response.HasStarted) return;

        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json";

        var correlationId = ctx.Response.Headers.TryGetValue(CorrelationIdMiddleware.HeaderName, out var v)
            ? v.ToString()
            : null;

        var payload = new
        {
            type = $"https://vorespant.dk/errors/{code}",
            title = code,
            status,
            detail,
            correlationId,
        };

        await ctx.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
