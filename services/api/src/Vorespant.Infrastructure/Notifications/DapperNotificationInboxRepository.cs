using System.Data;
using System.Text;
using Dapper;
using Vorespant.Application.Notifications.Dtos;
using Vorespant.Application.Notifications.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Notifications;

/// <summary>
/// Dapper-backed implementation of <see cref="INotificationInboxRepository"/>.
/// Sits on <c>vp.NotificationInbox(Id, UserId, Category, Severity, Title,
/// Body, DeepLink, StoreId, CreatedUtc, ReadUtc)</c> with a filtered index on
/// <c>(UserId) WHERE ReadUtc IS NULL</c> supporting the badge + unread-only
/// feed cheaply.
/// </summary>
/// <remarks>
/// The cursor is an opaque base64-encoded "CreatedUtc|Id" pair. The repository
/// doesn't expose the format to callers — rotating to a different encoding is
/// invisible to the API surface.
/// </remarks>
public sealed class DapperNotificationInboxRepository : INotificationInboxRepository
{
    private const int MinPage = 1;
    private const int MaxPage = 100;

    private readonly ISqlConnectionFactory _connections;

    public DapperNotificationInboxRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<NotificationInboxPageDto> GetPageAsync(
        string userId,
        string? cursor,
        int pageSize,
        bool onlyUnread,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        pageSize = Math.Clamp(pageSize, MinPage, MaxPage);
        var requested = pageSize + 1; // fetch one extra to decide if another page exists

        (DateTimeOffset? fromCreated, Guid? fromId) = ParseCursor(cursor);

        var sql = new StringBuilder();
        sql.Append("""
            SELECT TOP (@Requested)
                Id, Category, Severity, Title, Body, DeepLink, StoreId, CreatedUtc, ReadUtc
            FROM vp.NotificationInbox
            WHERE UserId = @UserId
        """);
        if (onlyUnread)
        {
            sql.Append(" AND ReadUtc IS NULL");
        }
        if (fromCreated is not null)
        {
            // Use the seek-method pagination — stable even when new rows arrive.
            sql.Append(" AND (CreatedUtc < @FromCreated OR (CreatedUtc = @FromCreated AND Id < @FromId))");
        }
        sql.Append(" ORDER BY CreatedUtc DESC, Id DESC;");

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        var rows = (await conn.QueryAsync<InboxRow>(new CommandDefinition(
            sql.ToString(),
            new
            {
                UserId = userId,
                Requested = requested,
                FromCreated = fromCreated,
                FromId = fromId,
            },
            cancellationToken: ct)).ConfigureAwait(false)).ToList();

        var items = rows.Take(pageSize)
            .Select(Map)
            .ToList();

        string? nextCursor = null;
        if (rows.Count > pageSize)
        {
            var last = rows[pageSize - 1];
            nextCursor = BuildCursor(last.CreatedUtc, last.Id);
        }

        var unread = await GetUnreadCountInternalAsync(conn, userId, ct).ConfigureAwait(false);
        return new NotificationInboxPageDto(items, unread, nextCursor);
    }

    /// <inheritdoc />
    public async Task<int> GetUnreadCountAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        return await GetUnreadCountInternalAsync(conn, userId, ct).ConfigureAwait(false);
    }

    private static Task<int> GetUnreadCountInternalAsync(IDbConnection conn, string userId, CancellationToken ct)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM vp.NotificationInbox
            WHERE UserId = @UserId AND ReadUtc IS NULL;
        """;
        return conn.ExecuteScalarAsync<int>(new CommandDefinition(
            sql, new { UserId = userId }, cancellationToken: ct));
    }

    /// <inheritdoc />
    public async Task<bool> MarkReadAsync(
        string userId,
        Guid itemId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = """
            UPDATE vp.NotificationInbox
            SET ReadUtc = SYSUTCDATETIME()
            WHERE Id = @Id AND UserId = @UserId AND ReadUtc IS NULL;
        """;

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { Id = itemId, UserId = userId },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);

        return affected == 1;
    }

    /// <inheritdoc />
    public async Task<int> MarkAllReadAsync(
        string userId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = """
            UPDATE vp.NotificationInbox
            SET ReadUtc = SYSUTCDATETIME()
            WHERE UserId = @UserId AND ReadUtc IS NULL;
        """;

        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { UserId = userId },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);
    }

    private static NotificationItemDto Map(InboxRow r) => new(
        Id: r.Id,
        Category: r.Category,
        Severity: r.Severity,
        Title: r.Title,
        Body: r.Body,
        DeepLink: r.DeepLink,
        StoreId: r.StoreId,
        CreatedUtc: r.CreatedUtc,
        ReadUtc: r.ReadUtc);

    private static string BuildCursor(DateTimeOffset createdUtc, Guid id)
    {
        // Round-trip safe format — ISO 8601 with offset + guid.
        var raw = $"{createdUtc:O}|{id:N}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }

    private static (DateTimeOffset? createdUtc, Guid? id) ParseCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return (null, null);
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = decoded.Split('|', 2);
            if (parts.Length != 2)
            {
                return (null, null);
            }

            if (DateTimeOffset.TryParse(parts[0], out var created) &&
                Guid.TryParseExact(parts[1], "N", out var id))
            {
                return (created, id);
            }
        }
        catch (FormatException)
        {
            // Malformed cursor → fall back to page 1. The clients should not
            // see this unless they're constructing cursors by hand.
        }

        return (null, null);
    }

    private sealed record InboxRow(
        Guid Id, string Category, string Severity, string Title,
        string? Body, string? DeepLink, string? StoreId,
        DateTimeOffset CreatedUtc, DateTimeOffset? ReadUtc);
}
