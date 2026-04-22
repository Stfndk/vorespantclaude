using Serilog;
using Vorespant.Api.Auth;
using Vorespant.Api.Health;
using Vorespant.Api.Middleware;
using Vorespant.Api.Modules;
using Vorespant.Application;
using Vorespant.Infrastructure;
using Vorespant.Observability;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Serilog + OpenTelemetry + Azure Monitor exporter + correlation — one call.
    // All services use the same stack so dashboards, alerts, and incident Kusto
    // queries work identically across api/dis-adapter/notifications/jobs.
    builder.AddVorespantTelemetry("vorespant-api");

    // Health checks — SQL, Redis, Service Bus. Offline-safe: missing env vars skip the check.
    builder.Services.AddVorespantHealthChecks(builder.Configuration);

    // API docs
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new() { Title = "Vores Pant API", Version = "v1" });
        c.EnableAnnotations();
    });

    // Auth — dual issuer (Entra External ID + DRS workforce). See ADR-004.
    builder.Services.AddVorespantAuth(builder.Configuration);

    // Application + Infrastructure + Modules
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddModules();

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddCors();

    var app = builder.Build();

    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<GlobalExceptionMiddleware>();
    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseAuthentication();
    app.UseAuthorization();

    // ---- Endpoints ----
    app.MapVorespantHealthEndpoints();
    app.MapModuleEndpoints();

    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Vorespant.Api terminated unexpectedly");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

return 0;

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
