using Dapper;
using Vorespant.Application.Kpi.Dtos;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Kpi;

/// <summary>
/// Dapper-backed read adapter over <c>vp.KpiSnapshot</c>. All reads go through
/// the shared <see cref="ISqlConnectionFactory"/> so AAD auth + retry policies
/// are consistent with the rest of the API.
/// </summary>
/// <remarks>
/// <para>
/// The table is append-only per day per store — the aggregate job upserts
/// using the unique index <c>UX_KpiSnapshot_Date_Scope_Store</c>. Queries use
/// the same index by filtering on <c>SnapshotDate + Scope + StoreId</c>.
/// </para>
/// <para>
/// For <see cref="GetLatestPerStoreAsync"/> we use a <c>SELECT TOP 1 … ORDER BY</c>
/// per store via <c>CROSS APPLY</c>, which the optimiser executes as an
/// index-seek per store id. For &lt;= 10 stores (the SCR-071 cap) this is
/// sub-10ms in staging.
/// </para>
/// </remarks>
public sealed class DapperKpiSnapshotRepository : IKpiSnapshotRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperKpiSnapshotRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<KpiSnapshot>> QueryAsync(
        string scope,
        IReadOnlyCollection<Guid> storeIds,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);

        // Short-circuit: store-scope + empty list = empty result. Prevents a
        // SQL error on `StoreId IN ()` and avoids a pointless round-trip.
        if (scope == "store" && storeIds.Count == 0)
        {
            return Array.Empty<KpiSnapshot>();
        }

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        const string storeSql = """
            SELECT Id, SnapshotDate, Scope, StoreId, MetricsJson, CreatedAt
            FROM vp.KpiSnapshot
            WHERE DeletedAt IS NULL
              AND Scope = @scope
              AND SnapshotDate BETWEEN @fromDate AND @toDate
              AND StoreId IN @storeIds
            ORDER BY SnapshotDate ASC, StoreId ASC
            """;

        const string platformSql = """
            SELECT Id, SnapshotDate, Scope, StoreId, MetricsJson, CreatedAt
            FROM vp.KpiSnapshot
            WHERE DeletedAt IS NULL
              AND Scope = @scope
              AND SnapshotDate BETWEEN @fromDate AND @toDate
            ORDER BY SnapshotDate ASC
            """;

        var rows = await conn.QueryAsync<Row>(
            new CommandDefinition(
                scope == "store" ? storeSql : platformSql,
                new
                {
                    scope,
                    fromDate = fromDate.ToDateTime(TimeOnly.MinValue),
                    toDate = toDate.ToDateTime(TimeOnly.MinValue),
                    storeIds,
                },
                cancellationToken: ct)).ConfigureAwait(false);

        return rows.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<KpiSnapshot>> GetLatestPerStoreAsync(
        IReadOnlyCollection<Guid> storeIds,
        DateOnly onDate,
        CancellationToken ct)
    {
        if (storeIds.Count == 0)
        {
            return Array.Empty<KpiSnapshot>();
        }

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        const string sql = """
            SELECT k.Id, k.SnapshotDate, k.Scope, k.StoreId, k.MetricsJson, k.CreatedAt
            FROM (SELECT value AS StoreId FROM STRING_SPLIT(@ids, ',')) s
            CROSS APPLY (
                SELECT TOP 1 k2.Id, k2.SnapshotDate, k2.Scope, k2.StoreId, k2.MetricsJson, k2.CreatedAt
                FROM vp.KpiSnapshot k2
                WHERE k2.DeletedAt IS NULL
                  AND k2.Scope = 'store'
                  AND k2.StoreId = s.StoreId
                  AND k2.SnapshotDate <= @onDate
                ORDER BY k2.SnapshotDate DESC
            ) k
            """;

        var csv = string.Join(",", storeIds);
        var rows = await conn.QueryAsync<Row>(
            new CommandDefinition(
                sql,
                new { ids = csv, onDate = onDate.ToDateTime(TimeOnly.MinValue) },
                cancellationToken: ct)).ConfigureAwait(false);

        return rows.Select(Map).ToList();
    }

    private static KpiSnapshot Map(Row r) => new(
        Id: r.Id,
        SnapshotDate: DateOnly.FromDateTime(r.SnapshotDate),
        Scope: r.Scope,
        StoreId: r.StoreId,
        MetricsJson: r.MetricsJson ?? string.Empty,
        CreatedAt: r.CreatedAt);

    /// <summary>Dapper row projection — field order matches the SELECT clauses.</summary>
    private sealed record Row(
        Guid Id,
        DateTime SnapshotDate,
        string Scope,
        Guid? StoreId,
        string? MetricsJson,
        DateTimeOffset CreatedAt);
}
