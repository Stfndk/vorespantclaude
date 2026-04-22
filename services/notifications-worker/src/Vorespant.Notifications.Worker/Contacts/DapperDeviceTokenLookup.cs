using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data;

namespace Vorespant.Notifications.Worker.Contacts;

/// <summary>
/// SQL Server adapter for <see cref="IDeviceTokenLookup"/>. Reads every active device token for
/// a user from <c>vp.DeviceToken</c>, ordered by last-seen DESC so the user's most recent
/// device comes first. Revocations set <c>RevokedUtc = SYSUTCDATETIME()</c> without deleting
/// the row — we keep an audit trail of unregistered devices.
/// </summary>
public sealed class DapperDeviceTokenLookup : IDeviceTokenLookup
{
    private const string SelectActiveSql = @"
SELECT Id, Token, Platform
FROM   vp.DeviceToken
WHERE  UserId = @UserId
  AND  RevokedUtc IS NULL
ORDER BY COALESCE(LastSeenUtc, RegisteredUtc) DESC;";

    private const string RevokeSql = @"
UPDATE vp.DeviceToken
SET    RevokedUtc = SYSUTCDATETIME()
WHERE  Id = @Id AND RevokedUtc IS NULL;";

    private readonly ISqlConnectionFactory _sqlFactory;
    private readonly ILogger<DapperDeviceTokenLookup> _logger;

    /// <summary>Creates a new lookup bound to the supplied SQL connection factory.</summary>
    public DapperDeviceTokenLookup(ISqlConnectionFactory sqlFactory, ILogger<DapperDeviceTokenLookup> logger)
    {
        _sqlFactory = sqlFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeviceToken>> GetActiveTokensAsync(string userId, CancellationToken ct = default)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<DeviceToken>(
            new CommandDefinition(SelectActiveSql, new { UserId = userId }, cancellationToken: ct))
            .ConfigureAwait(false);
        return rows.AsList();
    }

    /// <inheritdoc />
    public async Task RevokeTokenAsync(Guid tokenId, CancellationToken ct = default)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        var affected = await conn.ExecuteAsync(
            new CommandDefinition(RevokeSql, new { Id = tokenId }, cancellationToken: ct))
            .ConfigureAwait(false);
        if (affected == 0)
        {
            _logger.LogDebug("RevokeTokenAsync: token {TokenId} was already revoked or not found.", tokenId);
        }
    }
}
