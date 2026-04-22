using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;

namespace Vorespant.Application.Visits.Queries;

/// <summary>
/// Upcoming visits for a store — used by the store home screen's "next pickup"
/// widget and the drivers' route planner.
/// </summary>
/// <param name="StoreId">Store to list visits for.</param>
/// <param name="WindowDays">How far ahead to look (1–365). Defaults to 30.</param>
public sealed record ListUpcomingVisitsForStoreQuery(
    Guid StoreId,
    int WindowDays = 30) : IRequest<IReadOnlyList<VisitDto>>;

/// <summary>Handler for <see cref="ListUpcomingVisitsForStoreQuery"/>.</summary>
public sealed class ListUpcomingVisitsForStoreQueryHandler
    : IRequestHandler<ListUpcomingVisitsForStoreQuery, IReadOnlyList<VisitDto>>
{
    private readonly IVisitRepository _visits;
    private readonly IUserContext _user;
    private readonly ILogger<ListUpcomingVisitsForStoreQueryHandler> _log;

    public ListUpcomingVisitsForStoreQueryHandler(
        IVisitRepository visits,
        IUserContext user,
        ILogger<ListUpcomingVisitsForStoreQueryHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<IReadOnlyList<VisitDto>> Handle(
        ListUpcomingVisitsForStoreQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to list visits for store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var visits = await _visits
            .GetUpcomingForStoreAsync(request.StoreId, request.WindowDays, ct)
            .ConfigureAwait(false);

        return visits.Select(VisitDto.From).ToList();
    }
}
