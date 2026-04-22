namespace Vorespant.Notifications.Worker.FanOut;

/// <summary>
/// Resolves the set of user ids that must receive a notification for a given event. The worker
/// keeps this behind a port so the fan-out SQL is replaceable — stub in unit tests, Dapper
/// against <c>vp.UserStoreAccess</c>/<c>vp.UserRole</c> in production.
/// </summary>
public interface IRecipientResolver
{
    /// <summary>
    /// Returns the user ids entitled to receive a notification about <paramref name="context"/>.
    /// The implementation is responsible for de-duplicating.
    /// </summary>
    Task<IReadOnlyList<string>> ResolveAsync(RecipientContext context, CancellationToken ct);
}

/// <summary>
/// Input shape for recipient resolution. Callers specify any combination of filters; the resolver
/// applies the ones that make sense for the event type. Unknown / empty filters are ignored.
/// </summary>
public sealed record RecipientContext(
    string EventType,
    string? StoreId,
    string? RaisedByUserId,
    string? AssignedToUserId,
    string? DecidedByUserId,
    string? AudienceRoles,       // comma-separated role tokens (announcement fan-out)
    bool IncludeDrsStaff = false);
