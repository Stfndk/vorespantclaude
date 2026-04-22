using MediatR;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Ports;

namespace Vorespant.Application.Content.Queries;

/// <summary>
/// List training videos the caller can see. Per-user <c>Watched</c> flag is
/// joined in server-side.
/// </summary>
/// <remarks>
/// Unlike <see cref="GetArticlesQuery"/>/<see cref="GetFaqsQuery"/>, this one
/// is <b>not</b> cached — the response varies per user (watched flag) and
/// carries a short-lived SAS URL that must be reissued on every request.
/// </remarks>
public sealed record GetVideosQuery : IRequest<IReadOnlyList<VideoDto>>;

public sealed class GetVideosQueryHandler : IRequestHandler<GetVideosQuery, IReadOnlyList<VideoDto>>
{
    private readonly IContentRepository _repo;
    private readonly IUserContext _user;

    public GetVideosQueryHandler(IContentRepository repo, IUserContext user)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _user = user ?? throw new ArgumentNullException(nameof(user));
    }

    public async Task<IReadOnlyList<VideoDto>> Handle(GetVideosQuery request, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var roleToken = _user.Role.ToString().ToLowerInvariant();
        return await _repo.GetVideosAsync(roleToken, _user.UserId, ct).ConfigureAwait(false);
    }
}
