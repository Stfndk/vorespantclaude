using System.Data;
using Dapper;
using Vorespant.Data;

namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// SQL Server implementation of <see cref="IRecipientResolver"/>. Reads from
/// <c>vp.UserStoreAccess</c> and <c>vp.UserRole</c> to assemble the recipient set per event.
/// </summary>
/// <remarks>
/// Strategy by event type:
/// - <c>approval-decided</c>: raiser + every Købmand/Souschef/Distriktchef with access to the store.
/// - <c>visit-state-changed</c>: raiser + every Købmand with access to the store.
/// - <c>servicecase-state-changed</c>: raiser + assigned + every Souschef+ at the store.
/// - <c>rvm-reset-completed</c>: performer + every Souschef+ at the store.
/// - <c>announcement-published</c>: every user whose role token is in the audience list
///   (filtered by StoreId when supplied).
///
/// DRS staff (<c>DrsKs</c>, <c>DrsTsg</c>, <c>Hovedkontor</c>) are included only when the caller
/// sets <see cref="RecipientContext.IncludeDrsStaff"/> — this is opt-in to avoid blasting every
/// internal staff inbox with store-level events.
/// </remarks>
public sealed class DapperRecipientResolver : IRecipientResolver
{
    private readonly ISqlConnectionFactory _sqlFactory;

    /// <summary>
    /// Creates a new resolver bound to the supplied SQL connection factory.
    /// </summary>
    public DapperRecipientResolver(ISqlConnectionFactory sqlFactory)
    {
        _sqlFactory = sqlFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ResolveAsync(RecipientContext context, CancellationToken ct)
    {
        using var conn = await _sqlFactory.CreateAsync(ct).ConfigureAwait(false);
        return context.EventType switch
        {
            "approval-decided" or "visit-state-changed" or "servicecase-state-changed" or "rvm-reset-completed"
                => await ResolveStoreEventAsync(conn, context, ct).ConfigureAwait(false),
            "announcement-published"
                => await ResolveAnnouncementAsync(conn, context, ct).ConfigureAwait(false),
            _ => Array.Empty<string>(),
        };
    }

    private static async Task<IReadOnlyList<string>> ResolveStoreEventAsync(
        IDbConnection conn, RecipientContext context, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(context.StoreId)) return Array.Empty<string>();

        const string sql = @"
SELECT DISTINCT usa.UserId
FROM vp.UserStoreAccess usa
WHERE usa.StoreId = @StoreId
UNION
SELECT UserId = @RaisedByUserId WHERE @RaisedByUserId IS NOT NULL
UNION
SELECT UserId = @AssignedToUserId WHERE @AssignedToUserId IS NOT NULL
UNION
SELECT UserId = @DecidedByUserId WHERE @DecidedByUserId IS NOT NULL
UNION
SELECT ur.UserId FROM vp.UserRole ur
WHERE @IncludeDrsStaff = 1
  AND ur.RoleToken IN ('hovedkontor', 'drsks', 'drstsg');";

        var rows = await conn.QueryAsync<string>(new CommandDefinition(sql, new
        {
            context.StoreId,
            context.RaisedByUserId,
            context.AssignedToUserId,
            context.DecidedByUserId,
            IncludeDrsStaff = context.IncludeDrsStaff ? 1 : 0,
        }, cancellationToken: ct)).ConfigureAwait(false);

        return rows.Where(u => !string.IsNullOrWhiteSpace(u))
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .ToArray();
    }

    private static async Task<IReadOnlyList<string>> ResolveAnnouncementAsync(
        IDbConnection conn, RecipientContext context, CancellationToken ct)
    {
        // Audience = "all" matches every user. Otherwise split the comma list and match on
        // vp.UserRole.RoleToken. StoreFilter restricts fan-out to users with access to that store.
        const string sql = @"
SELECT DISTINCT ur.UserId
FROM vp.UserRole ur
LEFT JOIN vp.UserStoreAccess usa ON usa.UserId = ur.UserId
WHERE (@Audience = 'all'
       OR ur.RoleToken IN (SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@Audience, ',')))
  AND (@StoreFilter IS NULL OR usa.StoreId = @StoreFilter);";

        var audience = string.IsNullOrWhiteSpace(context.AudienceRoles) ? "all" : context.AudienceRoles!.ToLowerInvariant();
        var rows = await conn.QueryAsync<string>(new CommandDefinition(sql, new
        {
            Audience = audience,
            StoreFilter = context.StoreId,
        }, cancellationToken: ct)).ConfigureAwait(false);

        return rows.Where(u => !string.IsNullOrWhiteSpace(u))
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .ToArray();
    }
}
