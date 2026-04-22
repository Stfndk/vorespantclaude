using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Notifications.Commands;
using Vorespant.Application.Notifications.Dtos;
using Vorespant.Application.Notifications.Queries;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Api.Modules.Notifications;

/// <summary>
/// In-app notification feed, unread-badge probe, and notification preferences.
/// Backs journey JRN-010 (notifications centre) and the always-on header
/// badge. Wired by COMP-005 TASK-008.
/// </summary>
public static class NotificationsEndpoints
{
    /// <summary>Wire the <c>/api/v1/notifications/*</c> routes into the supplied group.</summary>
    public static void Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/notifications").WithTags("Notifications").RequireAuthorization();

        group.MapGet("/", GetInbox)
            .WithName("GetInbox")
            .Produces<NotificationInboxPageDto>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/unread-count", GetUnreadCount)
            .WithName("GetUnreadCount")
            .Produces<int>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost("/{id:guid}/read", MarkRead)
            .WithName("MarkNotificationRead")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/read-all", MarkAllRead)
            .WithName("MarkAllNotificationsRead")
            .Produces<int>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet("/preferences", GetPreferences)
            .WithName("GetNotificationPreferences")
            .Produces<IReadOnlyList<NotificationPreferenceDto>>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPut("/preferences", UpdatePreferences)
            .WithName("UpdateNotificationPreferences")
            .Produces<IReadOnlyList<NotificationPreferenceDto>>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Ok<NotificationInboxPageDto>> GetInbox(
        [FromQuery(Name = "cursor")] string? cursor,
        [FromQuery(Name = "pageSize")] int? pageSize,
        [FromQuery(Name = "onlyUnread")] bool? onlyUnread,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var page = await mediator.Send(
            new GetInboxQuery(cursor, pageSize ?? 25, onlyUnread ?? false), ct);
        return TypedResults.Ok(page);
    }

    private static async Task<Ok<int>> GetUnreadCount(
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var count = await mediator.Send(new GetUnreadCountQuery(), ct);
        return TypedResults.Ok(count);
    }

    private static async Task<NoContent> MarkRead(
        Guid id,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        await mediator.Send(new MarkReadCommand(id), ct);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<int>> MarkAllRead(
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var affected = await mediator.Send(new MarkAllReadCommand(), ct);
        return TypedResults.Ok(affected);
    }

    private static async Task<Ok<IReadOnlyList<NotificationPreferenceDto>>> GetPreferences(
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        // Preferences live inside the profile aggregate — delegate to the
        // profile query rather than duplicating the padding logic here.
        var profile = await mediator.Send(new Vorespant.Application.Profile.Queries.GetMyProfileQuery(), ct);
        return TypedResults.Ok(profile.NotificationPreferences);
    }

    private static async Task<Ok<IReadOnlyList<NotificationPreferenceDto>>> UpdatePreferences(
        [FromBody] UpdatePreferencesCommand command,
        [FromServices] IMediator mediator,
        CancellationToken ct)
    {
        var prefs = await mediator.Send(command, ct);
        return TypedResults.Ok(prefs);
    }
}
