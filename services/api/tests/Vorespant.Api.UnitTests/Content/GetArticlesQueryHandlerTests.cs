using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Ports;
using Vorespant.Application.Content.Queries;
using Vorespant.Application.Ports;
using Vorespant.Cache;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Content;

/// <summary>
/// Verifies the role-scoped cache contract for
/// <see cref="GetArticlesQueryHandler"/>. The cache key is per-role — any
/// change to the key shape is a backwards-incompatible cache wipe.
/// </summary>
public class GetArticlesQueryHandlerTests
{
    [Fact]
    public async Task Unauthenticated_caller_is_rejected_before_cache_or_db()
    {
        var (handler, repo, cache, user) = Build();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(new GetArticlesQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        await repo.DidNotReceiveWithAnyArgs().GetArticlesAsync(default!);
        await cache.DidNotReceiveWithAnyArgs()
            .GetOrSetAsync<IReadOnlyList<ArticleDto>>(default!, default!, default, default);
    }

    [Fact]
    public async Task Cache_key_is_scoped_to_lowercase_role_token()
    {
        var (handler, _, cache, user) = Build();
        user.Role.Returns(VoresPantRole.Kobmand);

        await handler.Handle(new GetArticlesQuery(), CancellationToken.None);

        await cache.Received(1).GetOrSetAsync<IReadOnlyList<ArticleDto>>(
            "content:articles:kobmand",
            Arg.Any<Func<CancellationToken, Task<IReadOnlyList<ArticleDto>>>>(),
            TimeSpan.FromMinutes(30),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cache_factory_delegates_to_repo_with_role_token()
    {
        var (handler, repo, cache, user) = Build();
        user.Role.Returns(VoresPantRole.Distriktchef);
        var expected = new List<ArticleDto>
        {
            new(Guid.NewGuid(), "guide-1", "Guide 1", "# Body", "håndtering", "all",
                new DateTimeOffset(2026, 04, 01, 09, 00, 00, TimeSpan.Zero))
        };

        // Route the cache through to the factory so we exercise the repo call.
        cache.GetOrSetAsync<IReadOnlyList<ArticleDto>>(
                Arg.Any<string>(),
                Arg.Any<Func<CancellationToken, Task<IReadOnlyList<ArticleDto>>>>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<IReadOnlyList<ArticleDto>>>>().Invoke(ci.Arg<CancellationToken>()));
        repo.GetArticlesAsync("distriktchef", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ArticleDto>>(expected));

        var actual = await handler.Handle(new GetArticlesQuery(), CancellationToken.None);

        actual.Should().BeEquivalentTo(expected);
        await repo.Received(1).GetArticlesAsync("distriktchef", Arg.Any<CancellationToken>());
    }

    private static (GetArticlesQueryHandler handler,
                    IContentRepository repo,
                    ICacheService cache,
                    IUserContext user) Build()
    {
        var repo = Substitute.For<IContentRepository>();
        var cache = Substitute.For<ICacheService>();
        var user = Substitute.For<IUserContext>();
        user.IsAuthenticated.Returns(true);
        user.Role.Returns(VoresPantRole.Flaskedreng);

        cache.GetOrSetAsync<IReadOnlyList<ArticleDto>>(
                Arg.Any<string>(),
                Arg.Any<Func<CancellationToken, Task<IReadOnlyList<ArticleDto>>>>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ArticleDto>>(Array.Empty<ArticleDto>()));

        return (new GetArticlesQueryHandler(repo, user, cache), repo, cache, user);
    }
}
