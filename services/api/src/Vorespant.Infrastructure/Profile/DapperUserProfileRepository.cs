using System.Data;
using System.Text.Json;
using Dapper;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Profile;

/// <summary>
/// Dapper-backed implementation of <see cref="IUserProfileRepository"/>. Sits on
/// the <c>vp.User</c>, <c>vp.UserStore</c>, <c>vp.Store</c>, and
/// <c>vp.NotificationPreferences</c> tables. All reads open a short-lived
/// connection via <see cref="ISqlConnectionFactory"/>; writes take the
/// caller's transaction so they commit atomically with the outbox row.
/// </summary>
/// <remarks>
/// The <c>vp.NotificationPreferences</c> schema stores the channel list +
/// quiet-hours as a single JSON blob in <c>Settings NVARCHAR(MAX)</c>. The
/// row shape is (UserId, Category, Enabled, MinimumSeverity, Settings). The
/// blob keeps the schema additive when new channels ship — no migration when
/// we add Teams / Slack channels later.
/// </remarks>
public sealed class DapperUserProfileRepository : IUserProfileRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperUserProfileRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<UserProfileRow?> GetAsync(string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        const string sql = """
            SELECT TOP 1
                UserId, DisplayName, Email, PreferredLocale, DefaultStoreId, LastSeenUtc
            FROM vp.[User]
            WHERE UserId = @UserId;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var raw = await conn.QuerySingleOrDefaultAsync<UserProfileRaw>(
            new CommandDefinition(sql, new { UserId = userId }, cancellationToken: ct))
            .ConfigureAwait(false);

        return raw is null
            ? null
            : new UserProfileRow(
                raw.UserId,
                raw.DisplayName,
                raw.Email,
                raw.PreferredLocale,
                raw.DefaultStoreId,
                raw.LastSeenUtc);
    }

    /// <inheritdoc />
    public async Task UpsertFromTokenAsync(
        string userId,
        string displayName,
        string email,
        string persona,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        const string sql = """
            MERGE vp.[User] AS t
            USING (SELECT @UserId AS UserId) AS s
            ON t.UserId = s.UserId
            WHEN MATCHED THEN UPDATE SET
                LastSeenUtc = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (UserId, DisplayName, Email, PreferredLocale, DefaultStoreId, Persona, LastSeenUtc)
                VALUES (@UserId, @DisplayName, @Email, 'da-DK', NULL, @Persona, SYSUTCDATETIME());
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        await conn.ExecuteAsync(new CommandDefinition(
            sql,
            new { UserId = userId, DisplayName = displayName, Email = email, Persona = persona },
            cancellationToken: ct)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateEditableFieldsAsync(
        string userId,
        string? displayName,
        string? preferredLocale,
        string? defaultStoreId,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        // COALESCE preserves existing values when the caller passes null.
        const string sql = """
            UPDATE vp.[User]
            SET DisplayName     = COALESCE(@DisplayName, DisplayName),
                PreferredLocale = COALESCE(@PreferredLocale, PreferredLocale),
                DefaultStoreId  = COALESCE(@DefaultStoreId, DefaultStoreId),
                LastSeenUtc     = SYSUTCDATETIME()
            WHERE UserId = @UserId;
        """;

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                UserId = userId,
                DisplayName = displayName,
                PreferredLocale = preferredLocale,
                DefaultStoreId = defaultStoreId,
            },
            transaction: transaction,
            cancellationToken: ct)).ConfigureAwait(false);

        if (affected == 0)
        {
            throw new KeyNotFoundException($"User {userId} not found.");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserStoreDto>> GetStoresAsync(
        string userId,
        IReadOnlyList<string>? accessibleStoreIds,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        // Two queries by flag: the store-persona path intersects with the
        // accessible list; the DRS wildcard path returns every assignment.
        var sqlWithFilter = """
            SELECT s.StoreId, s.Name, s.ChainId,
                   CASE WHEN u.DefaultStoreId = s.StoreId THEN 1 ELSE 0 END AS IsDefault
            FROM vp.UserStore us
            INNER JOIN vp.Store s ON s.StoreId = us.StoreId
            INNER JOIN vp.[User] u ON u.UserId = us.UserId
            WHERE us.UserId = @UserId
              AND s.StoreId IN @Accessible
            ORDER BY s.Name;
        """;

        var sqlUnfiltered = """
            SELECT s.StoreId, s.Name, s.ChainId,
                   CASE WHEN u.DefaultStoreId = s.StoreId THEN 1 ELSE 0 END AS IsDefault
            FROM vp.UserStore us
            INNER JOIN vp.Store s ON s.StoreId = us.StoreId
            INNER JOIN vp.[User] u ON u.UserId = us.UserId
            WHERE us.UserId = @UserId
            ORDER BY s.Name;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);

        if (accessibleStoreIds is null)
        {
            var rows = await conn.QueryAsync<StoreRaw>(
                new CommandDefinition(sqlUnfiltered, new { UserId = userId }, cancellationToken: ct))
                .ConfigureAwait(false);
            return rows.Select(Map).ToList();
        }

        if (accessibleStoreIds.Count == 0)
        {
            return Array.Empty<UserStoreDto>();
        }

        var filtered = await conn.QueryAsync<StoreRaw>(
            new CommandDefinition(
                sqlWithFilter,
                new { UserId = userId, Accessible = accessibleStoreIds },
                cancellationToken: ct)).ConfigureAwait(false);
        return filtered.Select(Map).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NotificationPreferenceDto>> GetNotificationPreferencesAsync(
        string userId,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        const string sql = """
            SELECT Category, Enabled, MinimumSeverity, Settings
            FROM vp.NotificationPreferences
            WHERE UserId = @UserId;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<PreferenceRaw>(
            new CommandDefinition(sql, new { UserId = userId }, cancellationToken: ct))
            .ConfigureAwait(false);

        var mapped = new List<NotificationPreferenceDto>();
        foreach (var row in rows)
        {
            mapped.Add(ParsePreference(row));
        }
        return mapped;
    }

    /// <inheritdoc />
    public async Task UpsertNotificationPreferencesAsync(
        string userId,
        IReadOnlyList<NotificationPreferenceDto> preferences,
        IDbConnection connection,
        IDbTransaction transaction,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        const string sql = """
            MERGE vp.NotificationPreferences AS t
            USING (SELECT @UserId AS UserId, @Category AS Category) AS s
            ON t.UserId = s.UserId AND t.Category = s.Category
            WHEN MATCHED THEN UPDATE SET
                Enabled = @Enabled,
                MinimumSeverity = @MinimumSeverity,
                Settings = @Settings,
                UpdatedUtc = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (UserId, Category, Enabled, MinimumSeverity, Settings, UpdatedUtc)
                VALUES (@UserId, @Category, @Enabled, @MinimumSeverity, @Settings, SYSUTCDATETIME());
        """;

        foreach (var pref in preferences)
        {
            var settings = JsonSerializer.Serialize(new
            {
                channels = pref.Channels,
                quietHoursStart = pref.QuietHoursStart,
                quietHoursEnd = pref.QuietHoursEnd,
            });

            await connection.ExecuteAsync(new CommandDefinition(
                sql,
                new
                {
                    UserId = userId,
                    Category = pref.Category,
                    Enabled = pref.Enabled,
                    MinimumSeverity = pref.MinimumSeverity,
                    Settings = settings,
                },
                transaction: transaction,
                cancellationToken: ct)).ConfigureAwait(false);
        }
    }

    private static UserStoreDto Map(StoreRaw r) => new(
        StoreId: r.StoreId,
        Name: r.Name,
        ChainId: r.ChainId,
        IsDefault: r.IsDefault);

    private static NotificationPreferenceDto ParsePreference(PreferenceRaw raw)
    {
        IReadOnlyList<string> channels = Array.Empty<string>();
        string? quietStart = null;
        string? quietEnd = null;

        if (!string.IsNullOrWhiteSpace(raw.Settings))
        {
            try
            {
                using var doc = JsonDocument.Parse(raw.Settings);
                var root = doc.RootElement;

                if (root.TryGetProperty("channels", out var channelsElem)
                    && channelsElem.ValueKind == JsonValueKind.Array)
                {
                    channels = channelsElem.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString()!)
                        .ToList();
                }

                if (root.TryGetProperty("quietHoursStart", out var qhs)
                    && qhs.ValueKind == JsonValueKind.String)
                {
                    quietStart = qhs.GetString();
                }

                if (root.TryGetProperty("quietHoursEnd", out var qhe)
                    && qhe.ValueKind == JsonValueKind.String)
                {
                    quietEnd = qhe.GetString();
                }
            }
            catch (JsonException)
            {
                // Bad row — default to empty channel list. The settings screen
                // will overwrite on next save.
            }
        }

        return new NotificationPreferenceDto(
            Category: raw.Category,
            Enabled: raw.Enabled,
            Channels: channels,
            MinimumSeverity: raw.MinimumSeverity,
            QuietHoursStart: quietStart,
            QuietHoursEnd: quietEnd);
    }

    private sealed record UserProfileRaw(
        string UserId, string DisplayName, string Email, string PreferredLocale,
        string? DefaultStoreId, DateTimeOffset LastSeenUtc);

    private sealed record StoreRaw(string StoreId, string Name, string ChainId, bool IsDefault);

    private sealed record PreferenceRaw(string Category, bool Enabled, string MinimumSeverity, string? Settings);
}
