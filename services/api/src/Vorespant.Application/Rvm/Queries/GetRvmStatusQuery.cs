using MediatR;
using Microsoft.Extensions.Options;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Combined status snapshot for a single RVM serial: current active alarms,
/// remaining reset quota for today, and any live service cases. Backs the
/// <c>GET /api/v1/rvm/{rvmId}/status</c> endpoint that fronts the reset
/// screen on the mobile app.
/// </summary>
public sealed record GetRvmStatusQuery(Guid StoreId, string RvmSerial) : IRequest<RvmStatusDto>;

/// <summary>
/// Combined projection of per-RVM status for the reset screen.
/// </summary>
public sealed record RvmStatusDto(
    string RvmSerial,
    Guid StoreId,
    IReadOnlyList<RvmAlarmDto> ActiveAlarms,
    int UsedResetsToday,
    int DailyCap,
    int RemainingResets,
    int LiveCaseCount);

/// <summary>Handler for <see cref="GetRvmStatusQuery"/>.</summary>
public sealed class GetRvmStatusQueryHandler : IRequestHandler<GetRvmStatusQuery, RvmStatusDto>
{
    private readonly IRvmAlarmRepository _alarms;
    private readonly IRvmResetRepository _resets;
    private readonly IServiceCaseRepository _cases;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly RvmQuotaOptions _quota;

    public GetRvmStatusQueryHandler(
        IRvmAlarmRepository alarms,
        IRvmResetRepository resets,
        IServiceCaseRepository cases,
        IUserContext user,
        IClock clock,
        IOptions<RvmQuotaOptions> quota)
    {
        _alarms = alarms ?? throw new ArgumentNullException(nameof(alarms));
        _resets = resets ?? throw new ArgumentNullException(nameof(resets));
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _quota = (quota ?? throw new ArgumentNullException(nameof(quota))).Value;
    }

    public async Task<RvmStatusDto> Handle(GetRvmStatusQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var serial = request.RvmSerial.Trim();
        var copenhagenDay = DateOnly.FromDateTime(_clock.CopenhagenNow.DateTime);

        var alarms = await _alarms.ListActiveForRvmAsync(serial, ct).ConfigureAwait(false);
        var used = await _resets.GetUsedResetsAsync(serial, copenhagenDay, ct).ConfigureAwait(false);
        var liveCases = await _cases.CountLiveForRvmAsync(serial, ct).ConfigureAwait(false);

        return new RvmStatusDto(
            RvmSerial: serial,
            StoreId: request.StoreId,
            ActiveAlarms: alarms.Select(RvmAlarmDto.FromDomain).ToList(),
            UsedResetsToday: used,
            DailyCap: _quota.DailyResetsPerRvm,
            RemainingResets: Math.Max(0, _quota.DailyResetsPerRvm - used),
            LiveCaseCount: liveCases);
    }
}
