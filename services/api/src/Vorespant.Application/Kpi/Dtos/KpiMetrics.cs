using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vorespant.Application.Kpi.Dtos;

/// <summary>
/// Strong-typed view of the metrics bag stored in <c>KpiSnapshot.MetricsJson</c>.
/// </summary>
/// <remarks>
/// <para>
/// The aggregate job writes a JSON object with these keys; readers (queries
/// and report builders) deserialise into this record. New metrics added by
/// the job are ignored by old readers via <see cref="JsonSerializerOptions"/>
/// defaults — forwards compatible with zero schema churn.
/// </para>
/// <para>
/// All counts are non-negative integers. All kroner amounts are stored in
/// øre (1 DKK = 100 øre) to avoid floating-point rounding; the renderer
/// divides by 100 when formatting. Reset + alarm counts are GAP-003 telemetry.
/// </para>
/// </remarks>
public sealed record KpiMetrics(
    [property: JsonPropertyName("visitsCompleted")] int VisitsCompleted,
    [property: JsonPropertyName("visitsAutoApproved")] int VisitsAutoApproved,
    [property: JsonPropertyName("visitsEscalated")] int VisitsEscalated,
    [property: JsonPropertyName("visitsCancelled")] int VisitsCancelled,
    [property: JsonPropertyName("rvmAlarmsOpened")] int RvmAlarmsOpened,
    [property: JsonPropertyName("rvmResetsSucceeded")] int RvmResetsSucceeded,
    [property: JsonPropertyName("rvmResetsFailed")] int RvmResetsFailed,
    [property: JsonPropertyName("serviceCasesOpened")] int ServiceCasesOpened,
    [property: JsonPropertyName("serviceCasesResolved")] int ServiceCasesResolved,
    [property: JsonPropertyName("depositReceiptsCount")] int DepositReceiptsCount,
    [property: JsonPropertyName("depositRefundedOre")] long DepositRefundedOre,
    [property: JsonPropertyName("activeStaffCount")] int ActiveStaffCount)
{
    /// <summary>
    /// Serialiser settings shared across the aggregate job and the readers so
    /// new fields flow forwards without a migration.
    /// </summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>An all-zero metrics bag — used when a snapshot is missing.</summary>
    public static readonly KpiMetrics Empty = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Parses the JSON bag; returns <see cref="Empty"/> on blank input.</summary>
    /// <param name="json">Raw JSON from <c>KpiSnapshot.MetricsJson</c>.</param>
    public static KpiMetrics FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<KpiMetrics>(json, JsonOptions) ?? Empty;
        }
        catch (JsonException)
        {
            // Corrupt row — don't crash the whole response. Treat as empty
            // and let the aggregate job re-write it on the next run.
            return Empty;
        }
    }

    /// <summary>Element-wise sum — used when rolling per-store rows into a region total.</summary>
    /// <param name="other">The other metrics bag to add to this one.</param>
    public KpiMetrics Plus(KpiMetrics other) => new(
        VisitsCompleted + other.VisitsCompleted,
        VisitsAutoApproved + other.VisitsAutoApproved,
        VisitsEscalated + other.VisitsEscalated,
        VisitsCancelled + other.VisitsCancelled,
        RvmAlarmsOpened + other.RvmAlarmsOpened,
        RvmResetsSucceeded + other.RvmResetsSucceeded,
        RvmResetsFailed + other.RvmResetsFailed,
        ServiceCasesOpened + other.ServiceCasesOpened,
        ServiceCasesResolved + other.ServiceCasesResolved,
        DepositReceiptsCount + other.DepositReceiptsCount,
        DepositRefundedOre + other.DepositRefundedOre,
        ActiveStaffCount + other.ActiveStaffCount);
}
