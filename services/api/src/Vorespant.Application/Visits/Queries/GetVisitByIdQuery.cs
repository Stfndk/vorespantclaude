using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;

namespace Vorespant.Application.Visits.Queries;

/// <summary>Fetches a single visit by id. Returns <c>null</c> when not found.</summary>
/// <param name="VisitId">Visit id to load.</param>
public sealed record GetVisitByIdQuery(Guid VisitId) : IRequest<VisitDto?>;

/// <summary>Handler for <see cref="GetVisitByIdQuery"/>.</summary>
public sealed class GetVisitByIdQueryHandler : IRequestHandler<GetVisitByIdQuery, VisitDto?>
{
    private readonly IVisitRepository _visits;
    private readonly IUserContext _user;
    private readonly ILogger<GetVisitByIdQueryHandler> _log;

    public GetVisitByIdQueryHandler(IVisitRepository visits, IUserContext user, ILogger<GetVisitByIdQueryHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<VisitDto?> Handle(GetVisitByIdQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var visit = await _visits.GetByIdAsync(request.VisitId, ct).ConfigureAwait(false);
        if (visit is null)
        {
            return null;
        }

        if (!_user.CanAccessStore(visit.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to read visit {VisitId} on store {StoreId} they don't belong to",
                _user.UserId, request.VisitId, visit.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {visit.StoreId}");
        }

        return VisitDto.From(visit);
    }
}
