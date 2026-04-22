namespace Vorespant.Data.Entities;

/// <summary>
/// Base shape for every Vores Pant aggregate root persisted in <c>vp.*</c>.
/// Mirrors the standard audit columns declared by V0001 and maintained by the
/// <c>TR_*_UpdatedAt</c> triggers: row identity, clustered insertion key,
/// audit timestamps, soft-delete marker, and the optimistic-concurrency token.
/// </summary>
/// <remarks>
/// Concrete entities should derive from this record <em>init-only</em> so they
/// remain immutable from the caller's perspective — mutations go through the
/// repository, which either loads a new instance or issues a parameterised
/// UPDATE. We deliberately avoid change-tracking (no EF); callers project the
/// row they want to persist.
/// </remarks>
public abstract record DataEntity
{
    /// <summary>Primary key (NEWSEQUENTIALID-generated).</summary>
    public Guid Id { get; init; }

    /// <summary>
    /// Clustered key that enforces insert-order storage. Populated by the
    /// database IDENTITY; callers must never set it on a new-row insert.
    /// </summary>
    public long ClusterKey { get; init; }

    /// <summary>Row-creation timestamp (UTC, populated by <c>SYSUTCDATETIME()</c>).</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Last-modified timestamp — bumped by the <c>TR_{Table}_UpdatedAt</c> trigger.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>
    /// Soft-delete marker. <see langword="null"/> for live rows; set to the
    /// deletion timestamp when a row has been tombstoned. Every read path
    /// must filter on <c>DeletedAt IS NULL</c> unless it explicitly needs
    /// historical rows (audit queries only).
    /// </summary>
    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>
    /// <c>ROWVERSION</c> token for optimistic concurrency. Include it in
    /// UPDATE WHERE clauses to detect lost-update races; a zero affected-row
    /// count signals a concurrency conflict.
    /// </summary>
    public byte[] RowVersion { get; init; } = Array.Empty<byte>();
}
