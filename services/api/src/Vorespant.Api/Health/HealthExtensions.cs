using System.Text.Json;
using Azure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Vorespant.Api.Health;

/// <summary>
/// Registers the Vores Pant API health check suite and maps the three health endpoints
/// (<c>/health/live</c>, <c>/health/ready</c>, <c>/health</c>) in the shape the Container
/// App probes and Application Insights availability test expect.
/// </summary>
/// <remarks>
/// The ACA probes for COMP-005 are wired as follows:
/// <list type="bullet">
///   <item><description>liveness  → <c>GET /health/live</c> (always 200 while the process is up).</description></item>
///   <item><description>readiness → <c>GET /health/ready</c> (503 if any dependency is unreachable).</description></item>
///   <item><description>startup   → <c>GET /health/live</c> (keeps the container out of rotation until the host is listening).</description></item>
/// </list>
/// Readiness drops a replica out of rotation within ~10 s of a dependency failing, which is
/// exactly the behaviour the ops team needs for graceful partial-outage handling (ADR-008).
/// </remarks>
public static class HealthExtensions
{
    /// <summary>Tag used to select the subset of checks that gate readiness.</summary>
    public const string ReadinessTag = "ready";

    private static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;

    /// <summary>
    /// Registers health checks for every dependency whose connection string is present in
    /// configuration. A check is skipped (and the endpoint reports <c>ready</c>) when the
    /// corresponding env var is empty — this keeps <c>docker compose up</c> runnable offline
    /// while ensuring staging / prod always check every dependency.
    /// </summary>
    /// <param name="services">The service collection to append to.</param>
    /// <param name="configuration">Configuration bound from env vars + Key Vault references.</param>
    /// <returns>The same <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddVorespantHealthChecks(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var builder = services.AddHealthChecks();

        var sqlConn = configuration.GetValue<string>("SQL_CONNECTION");
        if (!string.IsNullOrWhiteSpace(sqlConn))
        {
            builder.AddSqlServer(
                connectionString: sqlConn,
                name: "sql",
                failureStatus: HealthStatus.Unhealthy,
                tags: [ReadinessTag]);
        }

        var redisConn = configuration.GetValue<string>("REDIS_CONNECTION");
        if (!string.IsNullOrWhiteSpace(redisConn))
        {
            builder.AddRedis(
                redisConnectionString: redisConn,
                name: "redis",
                failureStatus: HealthStatus.Unhealthy,
                tags: [ReadinessTag]);
        }

        var serviceBusFqns = configuration.GetValue<string>("SERVICEBUS_FQNS");
        var serviceBusQueue = configuration.GetValue<string>("SERVICEBUS_OUTBOX_QUEUE");
        if (!string.IsNullOrWhiteSpace(serviceBusFqns) && !string.IsNullOrWhiteSpace(serviceBusQueue))
        {
            // Managed identity auth — the user-assigned MI on the Container App has
            // `Azure Service Bus Data Sender/Receiver` on the topic subscriptions.
            builder.AddAzureServiceBusQueue(
                fullyQualifiedNamespace: serviceBusFqns,
                queueName: serviceBusQueue,
                tokenCredential: new DefaultAzureCredential(),
                name: "servicebus",
                failureStatus: HealthStatus.Unhealthy,
                tags: [ReadinessTag]);
        }

        return services;
    }

    /// <summary>
    /// Maps the three public health endpoints. All three allow anonymous access — ACA
    /// probes run without JWTs and APIM bypasses auth on the health route.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder to extend.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IEndpointRouteBuilder MapVorespantHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health/live", () => Results.Ok(new { status = "live" }))
            .WithTags("Health")
            .AllowAnonymous()
            .ExcludeFromDescription();

        endpoints.MapGet("/health/ready", async (HealthCheckService svc, CancellationToken ct) =>
        {
            var report = await svc.CheckHealthAsync(r => r.Tags.Contains(ReadinessTag), ct);
            var payload = BuildReportPayload(report);
            return report.Status == HealthStatus.Healthy
                ? Results.Json(payload, statusCode: StatusCodes.Status200OK)
                : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
        })
            .WithTags("Health")
            .AllowAnonymous()
            .ExcludeFromDescription();

        endpoints.MapGet("/health", async (HealthCheckService svc, CancellationToken ct) =>
        {
            var report = await svc.CheckHealthAsync(ct);
            return Results.Json(new
            {
                status = report.Status.ToString(),
                version = Environment.GetEnvironmentVariable("GIT_SHA") ?? "local",
                uptime = (DateTimeOffset.UtcNow - StartedAt).ToString(@"d\.hh\:mm\:ss"),
                timestamp = DateTimeOffset.UtcNow,
                checks = report.Entries.Select(e => new
                {
                    name = e.Key,
                    status = e.Value.Status.ToString(),
                    durationMs = (int)e.Value.Duration.TotalMilliseconds,
                }),
            });
        })
            .WithTags("Health")
            .AllowAnonymous();

        return endpoints;
    }

    /// <summary>
    /// Builds the structured readiness payload containing each dependency's name, status
    /// and duration. Stack traces from failing checks are deliberately withheld — they go
    /// to Application Insights / Sentry only (see <c>definition-of-done.md#Security</c>).
    /// </summary>
    private static object BuildReportPayload(HealthReport report) => new
    {
        status = report.Status.ToString(),
        totalDurationMs = (int)report.TotalDuration.TotalMilliseconds,
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            durationMs = (int)e.Value.Duration.TotalMilliseconds,
            description = e.Value.Description,
        }),
    };
}
