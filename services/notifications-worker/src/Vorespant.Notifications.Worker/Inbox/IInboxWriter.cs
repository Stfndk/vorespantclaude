namespace Vorespant.Notifications.Worker.Inbox;

/// <summary>
/// Writes inbox rows into <c>vp.Notification</c>. Implementations must be idempotent on
/// <c>(UserId, SourceTopic, SourceMessageId)</c> because Service Bus delivery is at-least-once
/// and subscribers can be replayed during deploy rollbacks.
/// </summary>
public interface IInboxWriter
{
    /// <summary>
    /// Upserts a single inbox row. Returns <c>true</c> if a new row was inserted,
    /// <c>false</c> if an existing row matched on the idempotency key and was left untouched.
    /// </summary>
    Task<bool> UpsertAsync(InboxRow row, CancellationToken ct);

    /// <summary>
    /// Upserts many inbox rows in a single round-trip where the adapter supports it. Idempotency
    /// is enforced row-by-row — partial duplicates in the batch do not fail the whole call.
    /// Returns the number of rows that were newly inserted.
    /// </summary>
    Task<int> UpsertManyAsync(IReadOnlyList<InboxRow> rows, CancellationToken ct);
}
