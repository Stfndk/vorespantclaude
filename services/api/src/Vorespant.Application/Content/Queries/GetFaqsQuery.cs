using MediatR;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Ports;
using Vorespant.Cache;

namespace Vorespant.Application.Content.Queries;

/// <summary>List FAQ entries the caller can see, ordered by editor sort order.</summary>
public sealed record GetFaqsQuery : IRequest<IReadOnlyList<FaqDto>>;

/// <summary>
/// Same caching strategy as <see cref="GetArticlesQueryHandler"/> — 30-minute
/// per-role TTL. FAQs change rarely and we trade a single publish lag for a
/// much cheaper hot path.
/// </summary>
public sealed class GetFaqsQueryHandler : IRequestHandler<GetFaqsQuery, IReadOnlyList<FaqDto>>
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private readonly IContentRepository _repo;
    private readonly IUserContext _user;
    private readonly ICacheService _cache;

    public GetFaqsQueryHandler(IContentRepository repo, IUserContext user, ICacheService cache)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<IReadOnlyList<FaqDto>> Handle(GetFaqsQuery request, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var roleToken = _user.Role.ToString().ToLowerInvariant();
        var key = $"content:faqs:{roleToken}";

        return await _cache.GetOrSetAsync<IReadOnlyList<FaqDto>>(
            key,
            CacheTtl,
            async innerCt => await _repo.GetFaqsAsync(roleToken, innerCt).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }
}
