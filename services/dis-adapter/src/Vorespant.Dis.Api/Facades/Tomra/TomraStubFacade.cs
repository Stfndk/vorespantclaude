using Vorespant.Dis.Api.Stubs;
using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Facades.Tomra;

/// <summary>
/// Stub implementation of <see cref="ITomraFacade"/>. Sample data covers online + alarm + maintenance states.
/// Throughput numbers are synthesised from a rolling window so the mobile UI shows a live-looking chart.
/// </summary>
internal sealed class TomraStubFacade : ITomraFacade
{
    public Task<IReadOnlyList<RvmStatus>> GetRvmStatusForStoreAsync(string storeId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<RvmStatus>>(SampleData.RvmStatuses.Where(r => r.StoreId == storeId).ToArray());

    public Task<IReadOnlyList<RvmAlarm>> GetActiveAlarmsForStoreAsync(string storeId, CancellationToken ct = default)
    {
        var rvms = SampleData.RvmStatuses.Where(r => r.StoreId == storeId).Select(r => r.RvmId).ToHashSet();
        var active = SampleData.Alarms.Where(a => rvms.Contains(a.RvmId) && a.ClearedAtUtc is null).ToArray();
        return Task.FromResult<IReadOnlyList<RvmAlarm>>(active);
    }

    public Task<IReadOnlyList<RvmThroughput>> GetThroughputAsync(string storeId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default)
    {
        var buckets = new List<RvmThroughput>();
        var rvms = SampleData.RvmStatuses.Where(r => r.StoreId == storeId).ToArray();
        var rnd = new Random(unchecked(storeId.GetHashCode() ^ (int)fromUtc.ToUnixTimeSeconds()));
        foreach (var rvm in rvms)
        {
            for (var t = fromUtc; t < toUtc; t = t.AddHours(1))
            {
                var accepted = rnd.Next(40, 220);
                var rejected = rnd.Next(0, 15);
                buckets.Add(new RvmThroughput(rvm.RvmId, t, accepted, rejected, accepted * 1.2m));
            }
        }
        return Task.FromResult<IReadOnlyList<RvmThroughput>>(buckets);
    }

    public Task<bool> IssueResetCommandAsync(string rvmId, string reason, CancellationToken ct = default)
        // Stub: pretend the reset was accepted. Real implementation will call Tomra over DIS.
        => Task.FromResult(true);
}
