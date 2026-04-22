using System.Net;
using System.Text.Json;
using FluentValidation;
using Vorespant.Common;
using Vorespant.Domain.Rvm;
using Vorespant.Domain.Visits;

namespace Vorespant.Api.Middleware;

/// <summary>
/// Maps exceptions to RFC 9457 ProblemDetails responses. Stack traces never leak to clients.
/// </summary>
public sealed class GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx, ICorrelationAccessor correlation)
    {
        try
        {
            await next(ctx);
        }
        catch (ValidationException ex)
        {
            log.LogInformation("Validation failed ({Count} errors)", ex.Errors.Count());
            await WriteProblem(ctx, (int)HttpStatusCode.BadRequest, "validation", "Validation failed", correlation.Current.CorrelationId, new
            {
                errors = ex.Errors.GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()),
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            log.LogInformation(ex, "Unauthorized access");
            await WriteProblem(ctx, (int)HttpStatusCode.Unauthorized, "unauthorized", "Unauthorized", correlation.Current.CorrelationId);
        }
        catch (KeyNotFoundException ex)
        {
            log.LogInformation(ex, "Not found");
            await WriteProblem(ctx, (int)HttpStatusCode.NotFound, "not_found", ex.Message, correlation.Current.CorrelationId);
        }
        catch (VisitStateException ex)
        {
            log.LogInformation(ex, "Invalid visit state transition ({Code})", ex.Code);
            await WriteProblem(ctx, (int)HttpStatusCode.Conflict, ex.Code, ex.Message, correlation.Current.CorrelationId);
        }
        catch (ServiceCaseStateException ex)
        {
            log.LogInformation(ex, "Invalid service-case state transition ({Code})", ex.Code);
            await WriteProblem(ctx, (int)HttpStatusCode.Conflict, ex.Code, ex.Message, correlation.Current.CorrelationId);
        }
        catch (RvmQuotaExceededException ex)
        {
            // GAP-003 — 3 resets/RVM/day. Client is expected to offer the
            // "open a service case instead" affordance when it sees a 429.
            log.LogInformation(
                ex,
                "RVM quota exceeded for {Serial} ({Used}/{Cap})",
                ex.RvmSerial, ex.UsedResets, ex.DailyCap);
            await WriteProblem(
                ctx,
                (int)HttpStatusCode.TooManyRequests,
                RvmQuotaExceededException.ErrorCode,
                ex.Message,
                correlation.Current.CorrelationId,
                new
                {
                    rvmSerial = ex.RvmSerial,
                    usedResets = ex.UsedResets,
                    dailyCap = ex.DailyCap,
                });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("modified by another caller", StringComparison.OrdinalIgnoreCase))
        {
            // Optimistic-concurrency stale-RowVersion case emitted by handlers
            log.LogInformation(ex, "Optimistic concurrency conflict");
            await WriteProblem(ctx, (int)HttpStatusCode.Conflict, "concurrency_conflict", ex.Message, correlation.Current.CorrelationId);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Unhandled exception");
            await WriteProblem(ctx, (int)HttpStatusCode.InternalServerError, "server_error", "An unexpected error occurred", correlation.Current.CorrelationId);
        }
    }

    private static async Task WriteProblem(HttpContext ctx, int status, string code, string title, string correlationId, object? extensions = null)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json";
        var payload = new Dictionary<string, object?>
        {
            ["type"] = $"https://vorespant.dk/errors/{code}",
            ["title"] = title,
            ["status"] = status,
            ["correlationId"] = correlationId,
        };
        if (extensions is not null)
        {
            foreach (var prop in extensions.GetType().GetProperties())
            {
                payload[prop.Name] = prop.GetValue(extensions);
            }
        }
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
