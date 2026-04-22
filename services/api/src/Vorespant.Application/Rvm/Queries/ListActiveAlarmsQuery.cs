using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Lists active alarms (ClearedAt IS NULL) for a store, newest first. Used
/// by the RVM overview screen on the mobile app.
/// </summary>
/// <param name="StoreId">Store to filter by. Must be accessible to the caller.</param>
/// <param name="Take">Max rows to return. Hard-capped at 200 inside the handler.</param>
public sealed record ListActiveAlarmsQuery(Guid StoreId, int Take = 50) : IRequest<IReadOnlyList<RvmAlarmDto>>;

/// <summary>Handler for <see cref="ListActiveAlarmsQuery"/>.</summary>
public sealed class ListActiveAlarmsQueryHandler : IRequestHandler<ListActiveAlarmsQuery, IReadOnlyList<RvmAlarmDto>>
{
    private const int MaxTake = 200;

    private readonly IRvmAlarmRepository _alarms;
    private readonly IUserContext _user;
    private readonly ILogger<ListActiveAlarmsQueryHandler> _log;

    public ListActiveAlarmsQueryHandler(IRvmAlarmRepository alarms, IUserContext user, ILogger<ListActiveAlarmsQueryHandler> log)
    {
        _alarms = alarms ?? throw new ArgumentNullException(nameof(alarms));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<IReadOnlyList<RvmAlarmDto>> Handle(ListActiveAlarmsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to list alarms for store {StoreId} they don't belong to",
                _user.UserId, request.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var take = Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, MaxTake);
        var alarms = await _alarms.ListActiveForStoreAsync(request.StoreId, take, ct).ConfigureAwait(false);
        return alarms.Select(RvmAlarmDto.FromDomain).ToList();
    }
}
