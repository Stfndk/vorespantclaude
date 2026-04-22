using Dapper;
using Vorespant.Application.Kpi.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Kpi;

/// <summary>
/// Dapper-backed implementation of <see cref="IKpiStoreDirectory"/>. Resolves
/// store names and region memberships out of <c>vp.Store</c>.
/// </summary>
/// <remarks>
/// <para>
/// Region membership is modelled on the postal code prefix — the first two
/// characters of <c>PostalCode</c>. This is a placeholder for the proper
/// <c>vp.Region</c> table that COMP-008 will introduce; it covers SCR-070
/// acceptance tests today and becomes a one-query swap when that table lands.
/// </para>
/// <para>
/// The directory never exposes raw ADO.NET types — every method takes a
/// <c>CancellationToken</c> and returns a materialised collection so the
/// connection is released before the caller does any projection work.
/// </para>
/// </remarks>
public sealed class DapperKpiStoreDirectory : IKpiStoreDirectory
{
    private readonly ISqlConnectionFactory _connections;

    public DapperKpiStoreDirectory(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(
        IReadOnlyCollection<Guid> storeIds,
        CancellationToken ct)
    {
        if (storeIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        const string sql = """
            SELECT Id, COALESCE(NULLIF(TradingName, ''), LegalName) AS Name
            FROM vp.Store
            WHERE DeletedAt IS NULL
              AND Id IN @ids
            """;

        var rows = await conn.QueryAsync<(Guid Id, string Name)>(
            new CommandDefinition(sql, new { ids = storeIds }, cancellationToken: ct))
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.Name);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetStoreIdsForRegionAsync(
        string regionId,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(regionId);

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        // Placeholder: the V1 schema has no Region table; we match on the
        // first two characters of the PostalCode. COMP-008 replaces this with
        // a proper join onto vp.Region.
        const string sql = """
            SELECT Id
            FROM vp.Store
            WHERE DeletedAt IS NULL
              AND LEFT(PostalCode, LEN(@prefix)) = @prefix
            ORDER BY Id
            """;

        var rows = await conn.QueryAsync<Guid>(
            new CommandDefinition(sql, new { prefix = regionId }, cancellationToken: ct))
            .ConfigureAwait(false);

        return rows.ToArray();
    }
}
