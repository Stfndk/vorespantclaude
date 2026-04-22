using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Content.Commands;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Ports;
using Vorespant.Common;
using Xunit;

namespace Vorespant.Api.UnitTests.Content;

/// <summary>
/// Exercises the idempotent "watch started" mark. Unknown video ids are a 404
/// — the repo reports that via a <c>false</c> return value and the handler
/// translates it.
/// </summary>
public class MarkVideoWatchedCommandHandlerTests
{
    private const string UserId = "user-abc";
    private static readonly Guid VideoId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 10, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Unauthenticated_caller_is_rejected()
    {
        var (handler, _, user, _) = Build();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(new MarkVideoWatchedCommand(VideoId), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Unknown_video_surfaces_as_KeyNotFound()
    {
        var (handler, repo, _, _) = Build();
        repo.MarkVideoWatchedAsync(VideoId, UserId, Now, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));

        var act = () => handler.Handle(new MarkVideoWatchedCommand(VideoId), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Known_video_passes_and_delegates_to_repo_with_clock_stamp()
    {
        var (handler, repo, _, _) = Build();
        repo.MarkVideoWatchedAsync(VideoId, UserId, Now, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        await handler.Handle(new MarkVideoWatchedCommand(VideoId), CancellationToken.None);

        await repo.Received(1).MarkVideoWatchedAsync(VideoId, UserId, Now, Arg.Any<CancellationToken>());
    }

    private static (MarkVideoWatchedCommandHandler handler,
                    IContentRepository repo,
                    IUserContext user,
                    IClock clock) Build()
    {
        var repo = Substitute.For<IContentRepository>();
        var user = Substitute.For<IUserContext>();
        var clock = Substitute.For<IClock>();
        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);
        clock.UtcNow.Returns(Now);

        repo.MarkVideoWatchedAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        return (new MarkVideoWatchedCommandHandler(repo, user, clock), repo, user, clock);
    }
}
