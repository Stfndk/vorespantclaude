using Vorespant.Application.Content.Dtos;

namespace Vorespant.Application.Content.Ports;

/// <summary>
/// Reads (and tiny writes) for CMS-authored content. Articles, FAQs and
/// videos are published rarely and read often — the handler layer caches
/// these for 30 minutes to keep the hot path cheap.
/// </summary>
/// <remarks>
/// Videos additionally carry per-user watch state; <see cref="MarkVideoWatchedAsync"/>
/// is the single-row UPSERT the clients hit when playback starts.
/// </remarks>
public interface IContentRepository
{
    /// <summary>Return all articles visible to the given role token (or "all").</summary>
    Task<IReadOnlyList<ArticleDto>> GetArticlesAsync(string roleToken, CancellationToken ct = default);

    /// <summary>Return all FAQs visible to the given role token, ordered by SortOrder ascending.</summary>
    Task<IReadOnlyList<FaqDto>> GetFaqsAsync(string roleToken, CancellationToken ct = default);

    /// <summary>
    /// Return all videos visible to the given role token. <paramref name="userId"/>
    /// is used to populate the per-user <c>Watched</c> flag via a LEFT JOIN.
    /// </summary>
    Task<IReadOnlyList<VideoDto>> GetVideosAsync(string roleToken, string userId, CancellationToken ct = default);

    /// <summary>
    /// Record that the given user started watching the given video. Idempotent:
    /// repeating the call does not duplicate rows. Returns <c>false</c> when
    /// the video id is unknown (so callers can surface 404).
    /// </summary>
    Task<bool> MarkVideoWatchedAsync(Guid videoId, string userId, DateTimeOffset watchedUtc, CancellationToken ct = default);
}
