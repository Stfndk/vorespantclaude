using MediatR;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Ports;
using Vorespant.Cache;

namespace Vorespant.Application.Content.Queries;

/// <summary>List guides / articles the caller can see.</summary>
public sealed record GetArticlesQuery : IRequest<IReadOnlyList<ArticleDto>>;

/// <summary>
/// Returns articles scoped to the caller's role. Cached for 30 minutes per
/// role token — CMS edits roll out in at most one cache-lifetime, which is
/// the agreed publishing SLA.
/// </summary>
public sealed class GetArticlesQueryHandler : IRequestHandler<GetArticlesQuery, IReadOnlyList<ArticleDto>>
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private readonly IContentRepository _repo;
    private readonly IUserContext _user;
    private readonly ICacheService _cache;

    public GetArticlesQueryHandler(IContentRepository repo, IUserContext user, ICacheService cache)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<IReadOnlyList<ArticleDto>> Handle(GetArticlesQuery request, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var roleToken = _user.Role.ToString().ToLowerInvariant();
        var key = $"content:articles:{roleToken}";

        return await _cache.GetOrSetAsync<IReadOnlyList<ArticleDto>>(
            key,
            CacheTtl,
            async innerCt => await _repo.GetArticlesAsync(roleToken, innerCt).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }
}
