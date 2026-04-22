using Microsoft.Extensions.Logging;
using Vorespant.Data.Entities;
using Vorespant.Data.Extensions;

namespace Vorespant.Data.Repositories;

/// <summary>
/// Read/write access to the <c>vp.[User]</c> aggregate root.
/// </summary>
/// <remarks>
/// The sign-in path hits <see cref="GetByEntraObjectIdAsync"/> on every token
/// validation, so the unique index <c>UQ_User_EntraObjectId</c> is the hot
/// path. Inserts use OUTPUT to return the server-generated id.
/// </remarks>
public sealed class UserRepository : IRepository<User>
{
    private readonly ISqlConnectionFactory _connections;
    private readonly ILogger<UserRepository> _logger;

    public UserRepository(ISqlConnectionFactory connections, ILogger<UserRepository> logger)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    private const string SelectColumns =
        "Id, ClusterKey, EntraObjectId, Email, DisplayName, LanguageTag, " +
        "PrimaryStoreId, LastLoginAt, IsActive, CreatedAt, UpdatedAt, DeletedAt, RowVersion";

    /// <inheritdoc />
    public async Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.[User]
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QuerySingleOrDefaultAsync<User>(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
    }

    /// <summary>Lookup by Entra object id — the sign-in hot path.</summary>
    public async Task<User?> GetByEntraObjectIdAsync(Guid entraObjectId, CancellationToken ct = default)
    {
        const string sql = $@"
            SELECT {SelectColumns}
            FROM vp.[User]
            WHERE EntraObjectId = @EntraObjectId AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await conn.QuerySingleOrDefaultAsync<User>(sql, new { EntraObjectId = entraObjectId }, ct: ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Guid> InsertAsync(User entity, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        const string sql = @"
            INSERT INTO vp.[User] (
                EntraObjectId, Email, DisplayName, LanguageTag,
                PrimaryStoreId, LastLoginAt, IsActive)
            OUTPUT INSERTED.Id
            VALUES (
                @EntraObjectId, @Email, @DisplayName, @LanguageTag,
                @PrimaryStoreId, @LastLoginAt, @IsActive);";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var id = await conn.ExecuteScalarAsync<Guid>(sql, entity, ct: ct).ConfigureAwait(false);
        _logger.LogInformation("User {UserId} inserted (entra {EntraObjectId})", id, entity.EntraObjectId);
        return id;
    }

    /// <summary>
    /// Cheap last-login timestamp update. Runs without the RowVersion guard
    /// because lost-update concurrency on <c>LastLoginAt</c> is harmless —
    /// we always pick the latest UTC value.
    /// </summary>
    public async Task<bool> TouchLastLoginAsync(Guid id, DateTimeOffset loginAt, CancellationToken ct = default)
    {
        const string sql = @"
            UPDATE vp.[User]
            SET LastLoginAt = @LoginAt
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, new { Id = id, LoginAt = loginAt }, ct: ct).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public async Task<bool> SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        const string sql = @"
            UPDATE vp.[User]
            SET DeletedAt = SYSUTCDATETIME(),
                IsActive  = 0
            WHERE Id = @Id AND DeletedAt IS NULL;";

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.ExecuteAsync(sql, new { Id = id }, ct: ct).ConfigureAwait(false);
        if (rows == 1)
        {
            _logger.LogInformation("User {UserId} soft-deleted + deactivated", id);
            return true;
        }
        return false;
    }
}
