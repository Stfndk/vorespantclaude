using System.Data;
using System.Reflection;
using Dapper;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Data;
using Vorespant.Domain.Approvals;

namespace Vorespant.Infrastructure.Approvals;

/// <summary>
/// Dapper-backed implementation of <see cref="IApprovalRepository"/>. Sits on
/// <c>vp.Approval(Id, StoreId, Subject, Reason, Detail, Status, RaisedByUserId,
/// DecidedByUserId, DecisionNote, CreatedUtc, DecidedUtc, RowVersion)</c>.
/// Status is persisted as the lowercase enum name for readability in ad-hoc
/// queries.
/// </summary>
/// <remarks>
/// The aggregate's private setters are re-hydrated via reflection — the
/// tighter alternative would be a dedicated factory method on the aggregate,
/// but reflection keeps the aggregate free of persistence concerns and the
/// performance cost is irrelevant for a row-by-row get.
/// </remarks>
public sealed class DapperApprovalRepository : IApprovalRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperApprovalRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(
        ApprovalRequest request,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = """
            INSERT INTO vp.Approval
                (Id, StoreId, Subject, Reason, Detail, Status, RaisedByUserId, CreatedUtc)
            VALUES
                (@Id, @StoreId, @Subject, @Reason, @Detail, @Status, @RaisedByUserId, @CreatedUtc);
        """;

        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                request.Id,
                request.StoreId,
                request.Subject,
                request.Reason,
                request.Detail,
                Status = request.Status.ToString().ToLowerInvariant(),
                request.RaisedByUserId,
                request.CreatedUtc,
            },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);

        return request.Id;
    }

    /// <inheritdoc />
    public async Task<ApprovalRequest?> GetAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP 1
                Id, StoreId, Subject, Reason, Detail, Status,
                RaisedByUserId, DecidedByUserId, DecisionNote,
                CreatedUtc, DecidedUtc, RowVersion
            FROM vp.Approval
            WHERE Id = @Id;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<ApprovalRow>(new CommandDefinition(
            sql, new { Id = id }, cancellationToken: ct)).ConfigureAwait(false);

        return row is null ? null : Hydrate(row);
    }

    /// <inheritdoc />
    public async Task UpdateDecisionAsync(
        ApprovalRequest request,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        // Concurrency check: only update when the row-version matches what was read.
        const string sql = """
            UPDATE vp.Approval
            SET Status          = @Status,
                DecidedByUserId = @DecidedByUserId,
                DecisionNote    = @DecisionNote,
                DecidedUtc      = @DecidedUtc
            WHERE Id = @Id
              AND RowVersion = @RowVersion;
        """;

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                request.Id,
                Status = request.Status.ToString().ToLowerInvariant(),
                request.DecidedByUserId,
                request.DecisionNote,
                request.DecidedUtc,
                request.RowVersion,
            },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);

        if (affected == 0)
        {
            // Middleware surfaces this as 409 concurrency_conflict.
            throw new InvalidOperationException("modified");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApprovalDto>> ListPendingAsync(
        IReadOnlyList<string>? storeIds,
        int limit,
        CancellationToken ct = default)
    {
        if (storeIds is not null && storeIds.Count == 0)
        {
            return Array.Empty<ApprovalDto>();
        }

        // DRS-wildcard path: skip the IN-clause entirely. Two canned queries
        // keep the SQL readable and let the server use the right index.
        var sqlFiltered = """
            SELECT TOP (@Limit)
                Id, StoreId, Subject, Reason, Detail, Status,
                RaisedByUserId, DecidedByUserId, DecisionNote,
                CreatedUtc, DecidedUtc
            FROM vp.Approval
            WHERE Status = 'pending' AND StoreId IN @Stores
            ORDER BY CreatedUtc ASC, Id ASC;
        """;
        var sqlAll = """
            SELECT TOP (@Limit)
                Id, StoreId, Subject, Reason, Detail, Status,
                RaisedByUserId, DecidedByUserId, DecisionNote,
                CreatedUtc, DecidedUtc
            FROM vp.Approval
            WHERE Status = 'pending'
            ORDER BY CreatedUtc ASC, Id ASC;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        IEnumerable<ApprovalListRow> rows;
        if (storeIds is null)
        {
            rows = await conn.QueryAsync<ApprovalListRow>(new CommandDefinition(
                sqlAll, new { Limit = limit }, cancellationToken: ct)).ConfigureAwait(false);
        }
        else
        {
            rows = await conn.QueryAsync<ApprovalListRow>(new CommandDefinition(
                sqlFiltered,
                new { Limit = limit, Stores = storeIds },
                cancellationToken: ct)).ConfigureAwait(false);
        }

        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<ApprovalSummaryDto> GetPendingSummaryAsync(
        IReadOnlyList<string>? storeIds,
        CancellationToken ct = default)
    {
        if (storeIds is not null && storeIds.Count == 0)
        {
            return new ApprovalSummaryDto(0, null);
        }

        var sqlFiltered = """
            SELECT COUNT(1) AS PendingCount, MIN(CreatedUtc) AS OldestPendingUtc
            FROM vp.Approval
            WHERE Status = 'pending' AND StoreId IN @Stores;
        """;
        var sqlAll = """
            SELECT COUNT(1) AS PendingCount, MIN(CreatedUtc) AS OldestPendingUtc
            FROM vp.Approval
            WHERE Status = 'pending';
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        SummaryRow row;
        if (storeIds is null)
        {
            row = await conn.QuerySingleAsync<SummaryRow>(new CommandDefinition(
                sqlAll, cancellationToken: ct)).ConfigureAwait(false);
        }
        else
        {
            row = await conn.QuerySingleAsync<SummaryRow>(new CommandDefinition(
                sqlFiltered, new { Stores = storeIds }, cancellationToken: ct)).ConfigureAwait(false);
        }

        return new ApprovalSummaryDto(row.PendingCount, row.OldestPendingUtc);
    }

    private static ApprovalDto Map(ApprovalListRow r) => new(
        Id: r.Id,
        StoreId: r.StoreId,
        Subject: r.Subject,
        Reason: r.Reason,
        Detail: r.Detail,
        Status: r.Status,
        RaisedByUserId: r.RaisedByUserId,
        DecidedByUserId: r.DecidedByUserId,
        DecisionNote: r.DecisionNote,
        CreatedUtc: r.CreatedUtc,
        DecidedUtc: r.DecidedUtc);

    private static ApprovalRequest Hydrate(ApprovalRow row)
    {
        // Private-setter trick: construct via the parameterless private ctor
        // and stamp fields via reflection. Keeping this boundary-concern out
        // of the aggregate preserves the domain's plain-shape.
        var ctor = typeof(ApprovalRequest).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            binder: null, types: Type.EmptyTypes, modifiers: null)
            ?? throw new InvalidOperationException("ApprovalRequest parameterless ctor missing.");
        var aggregate = (ApprovalRequest)ctor.Invoke(null);

        SetProp(aggregate, nameof(ApprovalRequest.Id), row.Id);
        SetProp(aggregate, nameof(ApprovalRequest.StoreId), row.StoreId);
        SetProp(aggregate, nameof(ApprovalRequest.Subject), row.Subject);
        SetProp(aggregate, nameof(ApprovalRequest.Reason), row.Reason);
        SetProp(aggregate, nameof(ApprovalRequest.Detail), row.Detail);
        SetProp(aggregate, nameof(ApprovalRequest.Status), Enum.Parse<ApprovalStatus>(row.Status, ignoreCase: true));
        SetProp(aggregate, nameof(ApprovalRequest.RaisedByUserId), row.RaisedByUserId);
        SetProp(aggregate, nameof(ApprovalRequest.DecidedByUserId), row.DecidedByUserId);
        SetProp(aggregate, nameof(ApprovalRequest.DecisionNote), row.DecisionNote);
        SetProp(aggregate, nameof(ApprovalRequest.CreatedUtc), row.CreatedUtc);
        SetProp(aggregate, nameof(ApprovalRequest.DecidedUtc), row.DecidedUtc);
        SetProp(aggregate, nameof(ApprovalRequest.RowVersion), row.RowVersion ?? Array.Empty<byte>());

        return aggregate;
    }

    private static void SetProp(ApprovalRequest target, string propertyName, object? value)
    {
        var prop = typeof(ApprovalRequest).GetProperty(propertyName)
            ?? throw new InvalidOperationException($"Property {propertyName} not found.");
        prop.SetValue(target, value);
    }

    private sealed record ApprovalRow(
        Guid Id, string StoreId, string Subject, string Reason, string? Detail,
        string Status, string RaisedByUserId, string? DecidedByUserId, string? DecisionNote,
        DateTimeOffset CreatedUtc, DateTimeOffset? DecidedUtc, byte[]? RowVersion);

    private sealed record ApprovalListRow(
        Guid Id, string StoreId, string Subject, string Reason, string? Detail,
        string Status, string RaisedByUserId, string? DecidedByUserId, string? DecisionNote,
        DateTimeOffset CreatedUtc, DateTimeOffset? DecidedUtc);

    private sealed record SummaryRow(int PendingCount, DateTimeOffset? OldestPendingUtc);
}
