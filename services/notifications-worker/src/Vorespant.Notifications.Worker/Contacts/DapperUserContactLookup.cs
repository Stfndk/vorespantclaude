using Dapper;
using Microsoft.Extensions.Logging;
using Vorespant.Data;

namespace Vorespant.Notifications.Worker.Contacts;

/// <summary>
/// SQL Server adapter for <see cref="IUserContactLookup"/>. One-shot query against
/// <c>vp.UserContact</c> keyed on <c>UserId</c>.
/// </summary>
public sealed class DapperUserContactLookup : IUserContactLookup
{
    private const string LookupSql = @"
SELECT TOP 1 Email, EmailVerified, PhoneE164, PhoneVerified
FROM   vp.UserContact
WHERE  UserId = @UserId;";

    private readonly ISqlConnectionFactory _sqlFactory;
    private readonly ILogger<DapperUserContactLookup> _logger;

    /// <summary>Creates a new lookup bound to the supplied SQL connection factory.</summary>
    public DapperUserContactLookup(ISqlConnectionFactory sqlFactory, ILogger<DapperUserContactLookup> logger)
    {
        _sqlFactory = sqlFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<UserContact?> GetAsync(string userId, CancellationToken ct = default)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        var row = await conn.QuerySingleOrDefaultAsync<UserContact>(
            new CommandDefinition(LookupSql, new { UserId = userId }, cancellationToken: ct))
            .ConfigureAwait(false);

        if (row is null)
        {
            _logger.LogDebug("No UserContact row for {UserId} — channels unreachable.", userId);
        }
        return row;
    }
}
