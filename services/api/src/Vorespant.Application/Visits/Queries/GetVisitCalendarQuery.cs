using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Dtos;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Visits.Queries;

/// <summary>
/// Calendar view — every visit (including cancelled, so the UI can render
/// struck-through tiles) for a store inside a single calendar month in
/// Europe/Copenhagen time. Month boundaries are converted to UTC at the edges
/// so the repository query stays on the <c>IX_Visit_Store_ScheduledFor</c>
/// index.
/// </summary>
/// <param name="StoreId">Store to list visits for.</param>
/// <param name="Year">Calendar year (e.g. 2026).</param>
/// <param name="Month">Month number 1–12.</param>
public sealed record GetVisitCalendarQuery(
    Guid StoreId,
    int Year,
    int Month) : IRequest<IReadOnlyList<VisitDto>>;

/// <summary>Handler for <see cref="GetVisitCalendarQuery"/>.</summary>
public sealed class GetVisitCalendarQueryHandler
    : IRequestHandler<GetVisitCalendarQuery, IReadOnlyList<VisitDto>>
{
    private readonly IVisitRepository _visits;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly ILogger<GetVisitCalendarQueryHandler> _log;

    public GetVisitCalendarQueryHandler(
        IVisitRepository visits,
        IUserContext user,
        IClock clock,
        ILogger<GetVisitCalendarQueryHandler> log)
    {
        _visits = visits ?? throw new ArgumentNullException(nameof(visits));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<IReadOnlyList<VisitDto>> Handle(
        GetVisitCalendarQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        // paramName on these guards is `nameof(request)` — the analyzer (CA2208)
        // only considers actual method parameters, and inside a MediatR handler
        // the only parameter is `request`. The offending member is included in
        // the message instead.
        if (request.Month is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request), request.Month, "Month must be between 1 and 12.");
        }
        if (request.Year is < 2020 or > 2100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request), request.Year, "Year must be between 2020 and 2100.");
        }

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to load calendar for store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        // Local month → UTC window. Converting the local 00:00 boundary to UTC
        // handles the Copenhagen DST offset cleanly.
        var localStart = new DateTime(request.Year, request.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var localEnd = localStart.AddMonths(1);

        var fromUtc = new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(localStart, _clock.CopenhagenTz), TimeSpan.Zero);
        var untilUtc = new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(localEnd, _clock.CopenhagenTz), TimeSpan.Zero);

        var visits = await _visits
            .GetForStoreByRangeAsync(request.StoreId, fromUtc, untilUtc, ct)
            .ConfigureAwait(false);

        return visits.Select(VisitDto.From).ToList();
    }
}
