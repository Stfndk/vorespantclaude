using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Application.Profile.Queries;

namespace Vorespant.Application.Profile.Commands;

/// <summary>
/// Handles <see cref="UpdateMyProfileCommand"/> — applies the editable-field
/// patch inside a single SQL transaction and returns the freshly refreshed
/// profile DTO. No domain events are raised; profile changes are internal to
/// the API and do not propagate to other bounded contexts.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="UpdateMyProfileCommand.DefaultStoreId"/> change carries an
/// authZ check — the store must be in the caller's accessible set (DRS staff
/// pass the wildcard), otherwise a <see cref="UnauthorizedAccessException"/>
/// is thrown and mapped to 401 by the middleware.
/// </para>
/// <para>
/// The repository's <c>UpdateEditableFieldsAsync</c> throws
/// <see cref="KeyNotFoundException"/> on a missing row — which maps to 404 in
/// the middleware. This is a legitimate case: a user whose row was pruned
/// (Entra deprovisioning) and then still tries to patch their profile.
/// </para>
/// </remarks>
public sealed class UpdateMyProfileCommandHandler : IRequestHandler<UpdateMyProfileCommand, UserProfileDto>
{
    private readonly IUserProfileRepository _profiles;
    private readonly IUnitOfWork _uow;
    private readonly IUserContext _user;
    private readonly IMediator _mediator;
    private readonly ILogger<UpdateMyProfileCommandHandler> _log;

    public UpdateMyProfileCommandHandler(
        IUserProfileRepository profiles,
        IUnitOfWork uow,
        IUserContext user,
        IMediator mediator,
        ILogger<UpdateMyProfileCommandHandler> log)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _uow = uow ?? throw new ArgumentNullException(nameof(uow));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<UserProfileDto> Handle(UpdateMyProfileCommand request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        if (request.DefaultStoreId is { } store
            && !_user.CanAccessStore(store))
        {
            _log.LogWarning(
                "User {UserId} attempted to set default store {StoreId} outside their access set",
                _user.UserId, store);
            throw new UnauthorizedAccessException($"Caller has no access to store {store}.");
        }

        await using var scope = await _uow.BeginAsync(ct).ConfigureAwait(false);

        await _profiles.UpdateEditableFieldsAsync(
            _user.UserId,
            request.DisplayName,
            request.PreferredLocale,
            request.DefaultStoreId,
            scope.Connection,
            scope.Transaction,
            ct).ConfigureAwait(false);

        await scope.CommitAsync(ct).ConfigureAwait(false);

        _log.LogInformation(
            "Profile updated for {UserId} (displayName={SetDisplay}, locale={SetLocale}, defaultStore={SetStore})",
            _user.UserId,
            request.DisplayName is not null,
            request.PreferredLocale is not null,
            request.DefaultStoreId is not null);

        // Return the fresh view so the client doesn't need a follow-up GET.
        return await _mediator.Send(new GetMyProfileQuery(), ct).ConfigureAwait(false);
    }
}
