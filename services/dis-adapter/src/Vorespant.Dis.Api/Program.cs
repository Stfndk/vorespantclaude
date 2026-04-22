using Serilog;
using Serilog.Formatting.Compact;
using Vorespant.Dis.Api;
using Vorespant.Dis.Api.Endpoints;
using Vorespant.Dis.Api.Middleware;
using Vorespant.Observability;

// -----------------------------------------------------------------------------
// DIS Adapter — internal-only HTTP service that fronts Navision, Tomra, Zylinc
// and CRM. Runs in stub mode (sample data) until DIS_BASE_URL is configured.
// Auth: managed identity only (VNet-internal, no external ingress).
// -----------------------------------------------------------------------------

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(new CompactJsonFormatter())
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Serilog + OpenTelemetry + Azure Monitor + ICorrelationAccessor singleton.
    builder.AddVorespantTelemetry("vorespant-dis-adapter");

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
    builder.Services.AddHealthChecks();

    builder.Services.AddDisFacades(builder.Configuration);

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    // Order matters:
    //   1. CorrelationId    — stamp the id first so everything below can reference it.
    //   2. GlobalException  — convert thrown errors to problem+json before the audit layer
    //                         observes the status code (the audit middleware reads it in a
    //                         finally block, so both success and failure produce a row).
    //   3. DisAudit         — black-box trail; never allowed to fail the pipeline.
    app.UseMiddleware<CorrelationIdMiddleware>();
    app.UseMiddleware<GlobalExceptionMiddleware>();
    app.UseMiddleware<DisAuditMiddleware>();

    app.MapHealthEndpoints();
    app.MapNavisionEndpoints();
    app.MapTomraEndpoints();
    app.MapZylincEndpoints();
    app.MapCrmEndpoints();

    Log.Information("DIS Adapter starting. StubMode={StubMode}",
        string.IsNullOrWhiteSpace(builder.Configuration["DIS_BASE_URL"]));

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "DIS Adapter terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>Exposed for <see cref="Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory{TEntryPoint}"/>.</summary>
public partial class Program;
