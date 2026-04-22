using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Content.Commands;
using Vorespant.Application.Content.Dtos;
using Vorespant.Application.Content.Queries;

namespace Vorespant.Api.Modules.Content;

/// <summary>
/// CMS-managed content: articles / guides, FAQ and videos. All reads are
/// scoped to the caller's role token — a Flaskedreng only sees store-staff
/// material, a Distriktchef sees the manager guides, and so on. Announcements
/// land in the notifications inbox, not here.
/// </summary>
public static class ContentEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/content").WithTags("Content").RequireAuthorization();

        group.MapGet("/articles", GetArticlesAsync).WithName("GetArticles");
        // /guides is a legacy alias used by the mobile app build <= 2026.04 —
        // can retire once the client is rolled forward.
        group.MapGet("/guides", GetArticlesAsync).WithName("GetGuidesAlias");
        group.MapGet("/faqs", GetFaqsAsync).WithName("GetFaqs");
        group.MapGet("/videos", GetVideosAsync).WithName("GetVideos");
        group.MapPost("/videos/{id:guid}/watch", MarkWatchedAsync).WithName("MarkVideoWatched");

        // Announcements are fan-outs on the notifications inbox — this route
        // stays 501 until the notifications worker (COMP-006) finishes the
        // broadcast flow.
        group.MapGet("/announcements", () => Results.Problem(
            title: "Not implemented",
            detail: "Announcements ship with COMP-006 notifications worker.",
            statusCode: StatusCodes.Status501NotImplemented,
            type: "https://vorespant.dk/errors/not_implemented"));
    }

    private static async Task<Ok<IReadOnlyList<ArticleDto>>> GetArticlesAsync(
        [FromServices] IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetArticlesQuery(), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<IReadOnlyList<FaqDto>>> GetFaqsAsync(
        [FromServices] IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetFaqsQuery(), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<IReadOnlyList<VideoDto>>> GetVideosAsync(
        [FromServices] IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetVideosQuery(), ct).ConfigureAwait(false);
        return TypedResults.Ok(result);
    }

    private static async Task<NoContent> MarkWatchedAsync(
        Guid id, [FromServices] IMediator mediator, CancellationToken ct)
    {
        await mediator.Send(new MarkVideoWatchedCommand(id), ct).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
