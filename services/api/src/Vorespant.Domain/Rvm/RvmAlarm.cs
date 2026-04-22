namespace Vorespant.Domain.Rvm;

/// <summary>
/// An alarm raised by a Tomra RVM. Immutable value type — the identity is the
/// composite <c>(RvmSerial, AlarmCode, Occurrence)</c> tuple so Tomra can safely
/// emit the same code multiple times a day without clobbering history.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Id"/> is the surrogate primary key we assign on first ingest; the
/// business key is the composite above. Idempotent upsert by the business key
/// is required because Tomra's DIS sometimes replays events after a brief
/// connection drop.
/// </para>
/// <para>
/// <see cref="ClearedAt"/> is null while the alarm is active. Once the underlying
/// fault clears (either a successful reset or a heartbeat without the code)
/// Tomra raises a matching "clear" event and we stamp this column.
/// </para>
/// </remarks>
public sealed record RvmAlarm(
    Guid Id,
    Guid StoreId,
    string RvmSerial,
    string AlarmCode,
    RvmAlarmSeverity Severity,
    DateTimeOffset OccurredAt,
    DateTimeOffset? ClearedAt,
    string? Description)
{
    /// <summary>True when the machine is still reporting the fault.</summary>
    public bool IsActive => ClearedAt is null;

    /// <summary>Helper the endpoint layer calls to render the severity in lowercase API form.</summary>
    public string SeverityApi => Severity.ToString().ToLowerInvariant();
}
