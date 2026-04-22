using Microsoft.Extensions.Logging;
using Vorespant.Data.Entities;
using Vorespant.Data.Extensions;

namespace Vorespant.Data.Repositories;

/// <summary>
/// Read/write access to the <c>vp.Store</c> aggregate root.
/// </summary>
/// <remarks>
/// All queries soft-delete-filter by default (<c>DeletedAt IS NULL</c>). The
/// <see cref="GetByExternalCodeAsync"/> lookup is the Navision-sync entry
/// point; keep it non-retryable-safe by running inside the shared
/// transient-error pipeline (see <see cref="DapperExtensions.QuerySingleOrDefaultAsync"/>).
/// </remarks>
public sealed class StoreRepository : IRepository<Store>
{
    private readonly ISqlConnectionFactory _connections;
    private readonly ILogger<StoreRepository> _logger;

    public StoreRepository(ISqlConnectionFactory connections, ILogger<StoreRepository> logger)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private const string SelectColumns =
        "Id, ClusterKey, ExternalStoreCode, DisplayName, AddressLine1, AddressLine2, " +
        "PostalCode, City, CountryCode, ContactPhone, ContactEmail, PreferredPickupWeekday, " +
        "IsActive, CreatedAt, UpdatedAt, DeletedAt, RowVersion";

    /// <inheritdoc />
    public async Task<Store?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Store
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QuerySingleOrDefaultAsync<Store>(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Lookup by DRS-assigned store code (natural key on <c>ExternalStoreCode</c>).
    /// </summary>
    public async Task<Store?> GetByExternalCodeAsync(string externalStoreCode, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(externalStoreCode);
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Store
            WHERE ExternalStoreCode = @ExternalStoreCode AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QuerySingleOrDefaultAsync<Store>(sql, new { ExternalStoreCode = externalStoreCode }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns all active, non-deleted stores in ExternalStoreCode order. Intended for
    /// small-fleet scenarios (DRS has ~10k stores nationwide — fits comfortably in
    /// a single page for internal dashboards).
    /// </summary>
    public async Task<IReadOnlyList<Store>> ListActiveAsync(CancellationToken ct = default)
    {
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.Store
            WHERE DeletedAt IS NULL AND IsActive = 1
            ORDER BY ExternalStoreCode;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QueryAsync<Store>(sql, ct: ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(Store entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        const string sql = @"
            INSERT INTO vp.Store (
                ExternalStoreCode, DisplayName, AddressLine1, AddressLine2,
                PostalCode, City, CountryCode, ContactPhone, ContactEmail,
                PreferredPickupWeekday, IsActive)
            OUTPUT INSERTED.Id
            VALUES (
                @ExternalStoreCode, @DisplayName, @AddressLine1, @AddressLine2,
                @PostalCode, @City, @CountryCode, @ContactPhone, @ContactEmail,
                @PreferredPickupWeekday, @IsActive);";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var id = await conn.ExecuteScalarAsync<Guid>(sql, entity, ct: ct).ConfigureAwait(false);
        _logger.LogInformation("Store {StoreId} inserted (code {ExternalStoreCode})", id, entity.ExternalStoreCode);
        return id;
    }

    /// <summary>
    /// Updates mutable store details — does not change Id/ClusterKey/CreatedAt.
    /// Uses an optimistic-concurrency check on <c>RowVersion</c>.
    /// </summary>
    /// <returns><see langword="true"/> on success; <see langword="false"/> when the concurrency check fails.</returns>
    public async Task<bool> UpdateAsync(Store entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        const string sql = @"
            UPDATE vp.Store
            SET DisplayName            = @DisplayName,
                AddressLine1           = @AddressLine1,
                AddressLine2           = @AddressLine2,
                PostalCode             = @PostalCode,
                City                   = @City,
                CountryCode            = @CountryCode,
                ContactPhone           = @ContactPhone,
                ContactEmail           = @ContactEmail,
                PreferredPickupWeekday = @PreferredPickupWeekday,
                IsActive               = @IsActive
            WHERE Id = @Id
              AND RowVersion = @RowVersion
              AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, entity, ct: ct).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public async Task<bool> SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = @"
            UPDATE vp.Store
            SET DeletedAt = SYSUTCDATETIME()
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
        if (rows == 1)
        {
            _logger.LogInformation("Store {StoreId} soft-deleted", id);
            return true;
        }
        return false;
    }
}
