using Dapper;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Ports;
using Vorespant.Data;

namespace Vorespant.Infrastructure.Content;

/// <summary>
/// Dapper-backed <see cref="IContentRepository"/>. Sits on the CMS tables
/// <c>vp.Article(Id, Slug, Title, Body, Category, Audience, PublishedUtc)</c>,
/// <c>vp.Faq(Id, Question, Answer, Category, Audience, SortOrder)</c>, and
/// <c>vp.Video(Id, Slug, Title, Summary, Category, Audience, DurationSeconds,
/// BlobPath, PublishedUtc)</c> with the per-user <c>vp.VideoWatch(VideoId,
/// UserId, WatchedUtc)</c> table supplying the <c>Watched</c> flag.
/// </summary>
/// <remarks>
/// The <c>Audience</c> column is a comma-separated list of role tokens plus
/// the literal <c>"all"</c>. The role filter uses SQL Server's
/// <c>STRING_SPLIT</c> for portability — if/when we outgrow that, switch to a
/// proper membership table.
/// </remarks>
public sealed class DapperContentRepository : IContentRepository
{
    private readonly ISqlConnectionFactory _connections;

    public DapperContentRepository(ISqlConnectionFactory connections)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ArticleDto>> GetArticlesAsync(string roleToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleToken);

        const string sql = """
            SELECT Id, Slug, Title, Body, Category, Audience, PublishedUtc
            FROM vp.Article
            WHERE PublishedUtc <= SYSUTCDATETIME()
              AND (
                   Audience = 'all'
                OR EXISTS (SELECT 1 FROM STRING_SPLIT(Audience, ',') s
                           WHERE LTRIM(RTRIM(s.value)) IN ('all', @Role))
              )
            ORDER BY PublishedUtc DESC, Title ASC;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<ArticleDto>(new CommandDefinition(
            sql, new { Role = roleToken }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FaqDto>> GetFaqsAsync(string roleToken, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleToken);

        const string sql = """
            SELECT Id, Question, Answer, Category, SortOrder
            FROM vp.Faq
            WHERE Audience = 'all'
               OR EXISTS (SELECT 1 FROM STRING_SPLIT(Audience, ',') s
                          WHERE LTRIM(RTRIM(s.value)) IN ('all', @Role))
            ORDER BY SortOrder ASC, Question ASC;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<FaqDto>(new CommandDefinition(
            sql, new { Role = roleToken }, cancellationToken: ct)).ConfigureAwait(false);
        return rows.ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<VideoDto>> GetVideosAsync(string roleToken, string userId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        // Watched flag is a LEFT JOIN onto the per-user row. Completion
        // tracking is TODO once COMP-011 issues real video durations and
        // playback events; today we only track "watch started".
        const string sql = """
            SELECT v.Id, v.Slug, v.Title, v.Summary, v.Category, v.Audience,
                   v.DurationSeconds, v.BlobPath, v.PublishedUtc,
                   CASE WHEN w.UserId IS NULL THEN CAST(0 AS BIT) ELSE CAST(1 AS BIT) END AS Watched
            FROM vp.Video v
            LEFT JOIN vp.VideoWatch w ON w.VideoId = v.Id AND w.UserId = @UserId
            WHERE v.PublishedUtc <= SYSUTCDATETIME()
              AND (
                   v.Audience = 'all'
                OR EXISTS (SELECT 1 FROM STRING_SPLIT(v.Audience, ',') s
                           WHERE LTRIM(RTRIM(s.value)) IN ('all', @Role))
              )
            ORDER BY v.PublishedUtc DESC, v.Title ASC;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var rows = await conn.QueryAsync<VideoRow>(new CommandDefinition(
            sql, new { Role = roleToken, UserId = userId }, cancellationToken: ct)).ConfigureAwait(false);

        // StreamUrl stays empty until COMP-011 blob SAS is wired in — the
        // clients already know to re-poll when the field is empty, so we can
        // ship the list shape now without blocking on the media adapter.
        return rows.Select(r => new VideoDto(
            r.Id, r.Slug, r.Title, r.Summary, r.Category, r.Audience,
            TimeSpan.FromSeconds(r.DurationSeconds),
            StreamUrl: string.Empty,
            Watched: r.Watched,
            PublishedUtc: r.PublishedUtc)).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> MarkVideoWatchedAsync(Guid videoId, string userId, DateTimeOffset watchedUtc, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        // Two-step: check the video exists first, then idempotent upsert.
        // We keep them in a single round-trip via a CTE + conditional insert
        // so a retry on the same (VideoId, UserId) pair is a no-op.
        const string sql = """
            IF NOT EXISTS (SELECT 1 FROM vp.Video WHERE Id = @VideoId)
            BEGIN
                SELECT CAST(0 AS BIT) AS Known; RETURN;
            END;

            MERGE vp.VideoWatch AS target
            USING (SELECT @VideoId AS VideoId, @UserId AS UserId) AS src
            ON target.VideoId = src.VideoId AND target.UserId = src.UserId
            WHEN NOT MATCHED BY TARGET THEN
                INSERT (VideoId, UserId, WatchedUtc)
                VALUES (src.VideoId, src.UserId, @WatchedUtc);

            SELECT CAST(1 AS BIT) AS Known;
        """;

        using var conn = await _connections.CreateAsync(ct).ConfigureAwait(false);
        var known = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
            sql, new { VideoId = videoId, UserId = userId, WatchedUtc = watchedUtc },
            cancellationToken: ct)).ConfigureAwait(false);
        return known;
    }

    private sealed record VideoRow(
        Guid Id, string Slug, string Title, string? Summary, string Category,
        string Audience, int DurationSeconds, string BlobPath,
        DateTimeOffset PublishedUtc, bool Watched);
}
