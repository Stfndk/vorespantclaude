using Vorespant.Api.Modules.Admin;
using Vorespant.Api.Modules.Approvals;
using Vorespant.Api.Modules.Cases;
using Vorespant.Api.Modules.Content;
using Vorespant.Api.Modules.Kpi;
using Vorespant.Api.Modules.Notifications;
using Vorespant.Api.Modules.Profile;
using Vorespant.Api.Modules.Reports;
using Vorespant.Api.Modules.Rvm;
using Vorespant.Api.Modules.Visits;
using Vorespant.Infrastructure.Approvals;
using Vorespant.Infrastructure.Content;
using Vorespant.Infrastructure.Kpi;
using Vorespant.Infrastructure.Notifications;
using Vorespant.Infrastructure.Profile;
using Vorespant.Infrastructure.Rvm;
using Vorespant.Infrastructure.Visits;

namespace Vorespant.Api.Modules;

/// <summary>
/// Modular monolith — each module owns one functional area. Endpoints are wired here;
/// application + infrastructure services per module are registered via their own
/// <c>AddXxxModule</c> extension (to be filled in by COMP-005 TASK-005..008).
/// </summary>
public static class ModuleRegistration
{
    public static IServiceCollection AddModules(this IServiceCollection services)
    {
        // COMP-005 TASK-005 — Visits (pickup orders + wash-area visits)
        services.AddVisitsModule();

        // COMP-005 TASK-006 — RVM alarms, resets, service cases (GAP-003 quota)
        services.AddRvmModule();

        // COMP-005 TASK-007 — KPI dashboards + CSV/XLSX/PDF reports
        services.AddKpiModule();

        // COMP-005 TASK-008 — Profile + Onboarding (boot-time /profile/me + PATCH editable fields)
        services.AddProfileModule();

        // COMP-005 TASK-008 — Notifications inbox + preferences (GAP-007 categories)
        services.AddNotificationsModule();

        // COMP-005 TASK-008 — Approvals queue (GAP-001 ±10% deposit-deviation + generic købmand gate)
        services.AddApprovalsModule();

        // COMP-005 TASK-008 — Content (articles / FAQs / videos) with role-scoped caching
        services.AddContentModule();

        return services;
    }

    public static void MapModuleEndpoints(this WebApplication app)
    {
        // Swagger discovery is handled by Swashbuckle's EndpointsApiExplorer
        // wired in Program.cs — the ASP.NET Core `WithOpenApi()` extension
        // lives in the `Microsoft.AspNetCore.OpenApi` package which this
        // project deliberately does not reference (Swashbuckle is our
        // OpenAPI producer). A plain MapGroup is all we need.
        var api = app.MapGroup("/api/v1");

        VisitsEndpoints.Map(api);
        RvmEndpoints.Map(api);
        CasesEndpoints.Map(api);
        KpiEndpoints.Map(api);
        ReportsEndpoints.Map(api);
        ProfileEndpoints.Map(api);
        ApprovalsEndpoints.Map(api);
        ContentEndpoints.Map(api);
        NotificationsEndpoints.Map(api);
        AdminEndpoints.Map(api);
    }
}
