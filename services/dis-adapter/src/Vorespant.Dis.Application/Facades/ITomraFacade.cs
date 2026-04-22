namespace Vorespant.Dis.Application.Facades;

/// <summary>
/// Facade over Tomra RVM telemetry: device status, alarms, throughput counters.
/// Stubbed with realistic rolling sample data until the DIS contract lands (GAP-005).
/// </summary>
public interface ITomraFacade
{
    Task<IReadOnlyList<RvmStatus>> GetRvmStatusForStoreAsync(string storeId, CancellationToken ct = default);
    Task<IReadOnlyList<RvmAlarm>> GetActiveAlarmsForStoreAsync(string storeId, CancellationToken ct = default);
    Task<IReadOnlyList<RvmThroughput>> GetThroughputAsync(string storeId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default);
    Task<bool> IssueResetCommandAsync(string rvmId, string reason, CancellationToken ct = default);
}

public sealed record RvmStatus(string RvmId, string StoreId, string Model, string State, DateTimeOffset LastHeartbeatUtc, int ContainersTodayEmpty);
public sealed record RvmAlarm(string AlarmId, string RvmId, string Severity, string Code, string Description, DateTimeOffset RaisedAtUtc, DateTimeOffset? ClearedAtUtc);
public sealed record RvmThroughput(string RvmId, DateTimeOffset BucketStartUtc, int UnitsAccepted, int UnitsRejected, decimal DepositPayoutDkk);
