using MediatR;
using Microsoft.Extensions.Options;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Common;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Reset history for a store within a rolling window. Used by the reset
/// history tab on the mobile app and by DRS staff dashboards.
/// </summary>
public sealed record GetResetHistoryQuery(Guid StoreId, int WindowDays = 7) : IRequest<IReadOnlyList<RvmResetDto>>;

/// <summary>Handler for <see cref="GetResetHistoryQuery"/>.</summary>
public sealed class GetResetHistoryQueryHandler : IRequestHandler<GetResetHistoryQuery, IReadOnlyList<RvmResetDto>>
{
    private const int MaxWindowDays = 90;

    private readonly IRvmResetRepository _resets;
    private readonly IUserContext _user;
    private readonly IClock _clock;
    private readonly RvmQuotaOptions _quota;

    public GetResetHistoryQueryHandler(
        IRvmResetRepository resets,
        IUserContext user,
        IClock clock,
        IOptions<RvmQuotaOptions> quota)
    {
        _resets = resets ?? throw new ArgumentNullException(nameof(resets));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _quota = (quota ?? throw new ArgumentNullException(nameof(quota))).Value;
    }

    public async Task<IReadOnlyList<RvmResetDto>> Handle(GetResetHistoryQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var window = Math.Clamp(request.WindowDays <= 0 ? 7 : request.WindowDays, 1, MaxWindowDays);
        var rows = await _resets.ListRecentForStoreAsync(request.StoreId, window, ct).ConfigureAwait(false);
        var copenhagenDay = DateOnly.FromDateTime(_clock.CopenhagenNow.DateTime);

        // Per-serial "used today" is not a bulk-SELECT field on the row — compute it
        // here so the DTO tail projects correct quota context for the top-of-list serials.
        var usedBySerial = new Dictionary<string, int>();
        var results = new List<RvmResetDto>(rows.Count);
        foreach (var row in rows)
        {
            if (!usedBySerial.TryGetValue(row.RvmSerial, out var used))
            {
                used = await _resets.GetUsedResetsAsync(row.RvmSerial, copenhagenDay, ct).ConfigureAwait(false);
                usedBySerial[row.RvmSerial] = used;
            }
            results.Add(RvmResetDto.FromDomain(row, used, _quota.DailyResetsPerRvm));
        }
        return results;
    }
}
