using System.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Ports;

/// <summary>
/// Application-layer port over <c>rvm.RvmAlarm</c>. The alarm table is driven
/// by the DIS → Alarm Ingest worker (COMP-007): alarms are upserted with
/// composite natural key <c>(RvmSerial, AlarmCode, OccurredAt)</c>. The API
/// is mostly read-through here; writes exist so the same port can be exercised
/// by integration tests without standing up the worker.
/// </summary>
public interface IRvmAlarmRepository
{
    /// <summary>Load a single alarm by id. Returns <c>null</c> if absent.</summary>
    Task<RvmAlarm?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// List active (ClearedAt IS NULL) alarms for a store ordered by most
    /// recent <c>OccurredAt</c>. Used by <c>GET /api/v1/rvm/alarms</c>.
    /// </summary>
    Task<IReadOnlyList<RvmAlarm>> ListActiveForStoreAsync(
        Guid storeId,
        int take,
        CancellationToken ct = default);

    /// <summary>
    /// List active alarms for a specific RVM serial. Used by the reset
    /// screen to attach a <c>TriggeringAlarmId</c> to an outgoing reset.
    /// </summary>
    Task<IReadOnlyList<RvmAlarm>> ListActiveForRvmAsync(
        string rvmSerial,
        CancellationToken ct = default);

    /// <summary>
    /// Idempotent upsert keyed on <c>(RvmSerial, AlarmCode, OccurredAt)</c>.
    /// Returns the persisted id (new for an INSERT, existing for an UPDATE).
    /// </summary>
    Task<Guid> UpsertAsync(
        RvmAlarm alarm,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default);
}
