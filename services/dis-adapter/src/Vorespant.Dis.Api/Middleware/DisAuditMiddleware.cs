using System.Diagnostics;
using System.Security.Cryptography;
using Vorespant.Dis.Application.Audit;

namespace Vorespant.Dis.Api.Middleware;

/// <summary>
/// Wraps every DIS-routed HTTP request and emits one <see cref="DisAuditEntry"/> per call —
/// the black-box trail described in GAP-005 contract-drift investigations.
/// </summary>
/// <remarks>
/// <para>
/// Auditing happens <b>around</b> the pipeline so both success and failure paths produce a row.
/// Duration, status code, thrown exception type, and (for POST bodies) a SHA-256 payload hash are
/// captured. The raw body is never written to the audit table — only the hash.
/// </para>
/// <para>
/// Endpoints on <c>/health*</c> and <c>/swagger*</c> are skipped: they're probes and docs, not DIS
/// traffic, and including them would drown the table in noise.
/// </para>
/// <para>
/// Upstream classification is derived from the first URL segment (<c>/navision/...</c> →
/// <c>navision</c>, <c>/tomra/...</c> → <c>tomra</c>, etc.). When the adapter is running in stub
/// mode the upstream is suffixed with <c>-stub</c> so analysts can filter the two workloads apart.
/// </para>
/// </remarks>
internal sealed class DisAuditMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<DisAuditMiddleware> _logger;
    private readonly bool _stubMode;

    /// <summary>
    /// Creates the audit middleware.
    /// </summary>
    /// <param name="next">Next delegate in the pipeline.</param>
    /// <param name="logger">Used for middleware-internal failures (never audit writes).</param>
    /// <param name="configuration">Source of <c>DIS_BASE_URL</c> — empty == stub mode.</param>
    public DisAuditMiddleware(
        RequestDelegate next,
        ILogger<DisAuditMiddleware> logger,
        IConfiguration configuration)
    {
        _next = next;
        _logger = logger;
        _stubMode = string.IsNullOrWhiteSpace(configuration["DIS_BASE_URL"]);
    }

    public async Task InvokeAsync(HttpContext ctx, IDisAuditLog auditLog)
    {
        var path = ctx.Request.Path.Value ?? string.Empty;

        // Health + swagger never get audited — they'd drown out real DIS traffic.
        if (IsNonDisPath(path))
        {
            await _next(ctx);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        string? payloadHash = await TryHashRequestBodyAsync(ctx).ConfigureAwait(false);
        Exception? caught = null;

        try
        {
            await _next(ctx);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            caught = ex;
            throw;
        }
        finally
        {
            stopwatch.Stop();

            var correlationId = ctx.Response.Headers.TryGetValue(CorrelationIdMiddleware.HeaderName, out var v)
                ? v.ToString()
                : "missing";

            var entry = new DisAuditEntry(
                CorrelationId: correlationId,
                Upstream: ResolveUpstream(path, _stubMode),
                Operation: $"{ctx.Request.Method} {NormalisePath(path)}",
                StatusCode: ctx.Response.StatusCode,
                Duration: stopwatch.Elapsed,
                PayloadHash: payloadHash,
                ErrorType: caught?.GetType().Name,
                OccurredAt: DateTimeOffset.UtcNow);

            // IDisAuditLog contract is "never throws". Defence in depth — if a bad implementation
            // ever leaks, we still won't 5xx.
            try
            {
                await auditLog.RecordAsync(entry, ctx.RequestAborted).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "DIS audit writer threw — swallowed to protect the request path.");
            }
        }
    }

    /// <summary>
    /// Paths we never audit: liveness/readiness probes, swagger docs, and the root.
    /// </summary>
    private static bool IsNonDisPath(string path) =>
        path.StartsWith("/health", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/", StringComparison.Ordinal) ||
        path.Equals(string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// Maps the first URL segment to a DIS upstream tag. Unknown segments fall back to
    /// <c>unknown</c>, which still produces an audit row so we can diagnose rogue traffic.
    /// </summary>
    private static string ResolveUpstream(string path, bool stubMode)
    {
        var segments = path.Trim('/').Split('/', 2);
        var head = segments.Length > 0 ? segments[0].ToLowerInvariant() : "unknown";

        var upstream = head switch
        {
            "navision" => "navision",
            "tomra" => "tomra",
            "zylinc" => "zylinc",
            "crm" => "crm",
            _ => "unknown",
        };

        return stubMode ? $"{upstream}-stub" : upstream;
    }

    /// <summary>
    /// Strips numeric / GUID-looking path parameters so the audit table shows the route template,
    /// not per-row URLs. Keeps the table queryable without mushrooming the cardinality.
    /// </summary>
    private static string NormalisePath(string path)
    {
        if (string.IsNullOrEmpty(path)) return "/";

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            // numeric ids → {id}; guid-ish → {id}
            if (segments[i].Length > 0 && (char.IsDigit(segments[i][0]) || LooksLikeGuid(segments[i])))
            {
                segments[i] = "{id}";
            }
        }
        return "/" + string.Join('/', segments);
    }

    private static bool LooksLikeGuid(string segment) =>
        (segment.Length == 32 || segment.Length == 36) && Guid.TryParse(segment, out _);

    /// <summary>
    /// Buffers the request body (if any), computes SHA-256, and returns the first 16 bytes as
    /// lowercase hex. Rewinds the body stream so downstream handlers see the same bytes.
    /// </summary>
    /// <remarks>
    /// Only JSON request bodies up to 1 MB are hashed — larger payloads are logged as
    /// <c>oversized</c>, binary payloads (unlikely for DIS) are tagged <c>non-json</c>. Hashing
    /// the body rather than storing it keeps the audit trail PII-free.
    /// </remarks>
    private static async Task<string?> TryHashRequestBodyAsync(HttpContext ctx)
    {
        if (!HttpMethods.IsPost(ctx.Request.Method) &&
            !HttpMethods.IsPut(ctx.Request.Method) &&
            !HttpMethods.IsPatch(ctx.Request.Method))
        {
            // Idempotent verbs have no payload to hash — matches the IDisAuditLog contract
            // which allows PayloadHash to be null for GETs.
            return null;
        }

        if (ctx.Request.ContentLength is > 1_048_576)
        {
            return "oversized";
        }

        var contentType = ctx.Request.ContentType;
        if (contentType is null || !contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return "non-json";
        }

        ctx.Request.EnableBuffering();
        ctx.Request.Body.Position = 0;

        using var ms = new MemoryStream();
        await ctx.Request.Body.CopyToAsync(ms).ConfigureAwait(false);
        var bytes = ms.ToArray();

        ctx.Request.Body.Position = 0; // rewind — handler needs to read it too.

        if (bytes.Length == 0)
        {
            return null;
        }

        var full = SHA256.HashData(bytes);
        // First 16 bytes is plenty for audit-trail matching without bloating the column.
        return Convert.ToHexString(full, 0, 16).ToLowerInvariant();
    }
}
