using System.Data;
using Dapper;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Data;
using Vorespant.Domain.Rvm;

namespace Vorespant.Infrastructure.Rvm;

/// <summary>
/// Dapper-backed adapter for <see cref="IServiceCaseRepository"/>. Targets
/// <c>rvm.ServiceCase</c> — see the V0005 schema migration.
/// </summary>
public sealed class DapperServiceCaseRepository : IServiceCaseRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperServiceCaseRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<ServiceCase?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<CaseRow>(new CommandDefinition(
            "SELECT Id, StoreId, RvmSerial, Status, Description, OpenedByUserId, AssignedToUserId, " +
            "TomraTicketId, Reason, OpenedAt, ClosedAt, RowVersion " +
            "FROM rvm.ServiceCase WHERE Id = @id",
            new { id },
            cancellationToken: ct)).ConfigureAwait(false);
        return row is null ? null : Map(row);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ServiceCase>> ListForStoreAsync(
        Guid storeId,
        IReadOnlyCollection<ServiceCaseStatus> statuses,
        int take,
        CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var hasFilter = statuses is { Count: > 0 };
        var statusStrings = hasFilter ? statuses!.Select(s => s.ToString()).ToArray() : Array.Empty<string>();

        var sql = hasFilter
            ? "SELECT TOP (@take) Id, StoreId, RvmSerial, Status, Description, OpenedByUserId, AssignedToUserId, " +
              "TomraTicketId, Reason, OpenedAt, ClosedAt, RowVersion " +
              "FROM rvm.ServiceCase WHERE StoreId = @storeId AND Status IN @statuses " +
              "ORDER BY OpenedAt DESC"
            : "SELECT TOP (@take) Id, StoreId, RvmSerial, Status, Description, OpenedByUserId, AssignedToUserId, " +
              "TomraTicketId, Reason, OpenedAt, ClosedAt, RowVersion " +
              "FROM rvm.ServiceCase WHERE StoreId = @storeId " +
              "ORDER BY OpenedAt DESC";

        var rows = await conn.QueryAsync<CaseRow>(new CommandDefinition(
            sql,
            new { storeId, take, statuses = statusStrings },
            cancellationToken: ct)).ConfigureAwait(false);
        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<int> CountLiveForRvmAsync(string rvmSerial, CancellationToken ct = default)
    {
        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var count = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM rvm.ServiceCase " +
            "WHERE RvmSerial = @rvmSerial AND Status IN ('Open','InProgress','Escalated','Resolved')",
            new { rvmSerial },
            cancellationToken: ct)).ConfigureAwait(false);
        return count;
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(
        ServiceCase serviceCase,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serviceCase);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
INSERT INTO rvm.ServiceCase
    (Id, StoreId, RvmSerial, Status, Description, OpenedByUserId, AssignedToUserId,
     TomraTicketId, Reason, OpenedAt, ClosedAt)
OUTPUT inserted.Id
VALUES
    (COALESCE(NULLIF(@Id, '00000000-0000-0000-0000-000000000000'), NEWID()),
     @StoreId, @RvmSerial, @Status, @Description, @OpenedByUserId, @AssignedToUserId,
     @TomraTicketId, @Reason, @OpenedAt, @ClosedAt);";

        var cmd = new CommandDefinition(sql, new
        {
            serviceCase.Id,
            serviceCase.StoreId,
            serviceCase.RvmSerial,
            Status = serviceCase.Status.ToString(),
            serviceCase.Description,
            serviceCase.OpenedByUserId,
            serviceCase.AssignedToUserId,
            serviceCase.TomraTicketId,
            serviceCase.Reason,
            serviceCase.OpenedAt,
            serviceCase.ClosedAt,
        }, transaction, cancellationToken: ct);

        return await connection.ExecuteScalarAsync<Guid>(cmd).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(
        ServiceCase serviceCase,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serviceCase);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = @"
UPDATE rvm.ServiceCase
   SET Status            = @Status,
       Description       = @Description,
       AssignedToUserId  = @AssignedToUserId,
       TomraTicketId     = @TomraTicketId,
       Reason            = @Reason,
       ClosedAt          = @ClosedAt
 WHERE Id = @Id
   AND (@RowVersion IS NULL OR RowVersion = @RowVersion);";

        var cmd = new CommandDefinition(sql, new
        {
            serviceCase.Id,
            Status = serviceCase.Status.ToString(),
            serviceCase.Description,
            serviceCase.AssignedToUserId,
            serviceCase.TomraTicketId,
            serviceCase.Reason,
            serviceCase.ClosedAt,
            serviceCase.RowVersion,
        }, transaction, cancellationToken: ct);

        var rows = await connection.ExecuteAsync(cmd).ConfigureAwait(false);
        return rows == 1;
    }

    private static ServiceCase Map(CaseRow r) => ServiceCase.Hydrate(
        id: r.Id,
        storeId: r.StoreId,
        rvmSerial: r.RvmSerial,
        status: Enum.TryParse<ServiceCaseStatus>(r.Status, ignoreCase: true, out var s) ? s : ServiceCaseStatus.Unknown,
        description: r.Description,
        openedByUserId: r.OpenedByUserId,
        assignedToUserId: r.AssignedToUserId,
        tomraTicketId: r.TomraTicketId,
        reason: r.Reason,
        openedAt: r.OpenedAt,
        closedAt: r.ClosedAt,
        rowVersion: r.RowVersion);

    private sealed class CaseRow
    {
        public Guid Id { get; set; }
        public Guid StoreId { get; set; }
        public string RvmSerial { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Guid OpenedByUserId { get; set; }
        public Guid? AssignedToUserId { get; set; }
        public string? TomraTicketId { get; set; }
        public string? Reason { get; set; }
        public DateTimeOffset OpenedAt { get; set; }
        public DateTimeOffset? ClosedAt { get; set; }
        public byte[]? RowVersion { get; set; }
    }
}
