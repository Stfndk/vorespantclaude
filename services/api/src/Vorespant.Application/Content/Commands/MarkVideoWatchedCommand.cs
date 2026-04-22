using MediatR;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Content.Commands;

/// <summary>
/// Record that the caller started watching <paramref name="VideoId"/>.
/// Idempotent — repeating the call does not duplicate watch rows.
/// </summary>
public sealed record MarkVideoWatchedCommand(Guid VideoId) : IRequest<Unit>;

public sealed class MarkVideoWatchedCommandHandler : IRequestHandler<MarkVideoWatchedCommand, Unit>
{
    private readonly IContentRepository _repo;
    private readonly IUserContext _user;
    private readonly IClock _clock;

    public MarkVideoWatchedCommandHandler(IContentRepository repo, IUserContext user, IClock clock)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<Unit> Handle(MarkVideoWatchedCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var known = await _repo.MarkVideoWatchedAsync(request.VideoId, _user.UserId, _clock.UtcNow, ct).ConfigureAwait(false);
        if (!known)
        {
            throw new KeyNotFoundException($"Video {request.VideoId} not found.");
        }

        return Unit.Value;
    }
}
