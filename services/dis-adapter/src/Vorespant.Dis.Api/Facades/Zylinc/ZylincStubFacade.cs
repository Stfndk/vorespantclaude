using System.Collections.Concurrent;
using Vorespant.Dis.Api.Stubs;
using Vorespant.Dis.Application.Facades;

namespace Vorespant.Dis.Api.Facades.Zylinc;

/// <summary>
/// Stub implementation of <see cref="IZylincFacade"/>. Open cases come from <see cref="SampleData"/>.
/// Newly created cases are stored in-memory so the end-to-end create → list flow works locally.
/// </summary>
internal sealed class ZylincStubFacade : IZylincFacade
{
    private static readonly ConcurrentDictionary<string, ZylincCase> CreatedCases = new();

    public Task<IReadOnlyList<ZylincCase>> GetOpenCasesForStoreAsync(string storeId, CancellationToken ct = default)
    {
        var canned = SampleData.OpenCases.Where(c => c.StoreId == storeId);
        var inMemory = CreatedCases.Values.Where(c => c.StoreId == storeId && c.ResolvedAtUtc is null);
        return Task.FromResult<IReadOnlyList<ZylincCase>>(canned.Concat(inMemory).ToArray());
    }

    public Task<ZylincCase?> GetCaseAsync(string caseId, CancellationToken ct = default)
    {
        var found = SampleData.OpenCases.FirstOrDefault(c => c.Id == caseId)
                    ?? (CreatedCases.TryGetValue(caseId, out var c) ? c : null);
        return Task.FromResult(found);
    }

    public Task<string> CreateCaseAsync(NewZylincCase newCase, CancellationToken ct = default)
    {
        var id = $"CASE-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        var @case = new ZylincCase(
            Id: id,
            StoreId: newCase.StoreId,
            RvmId: newCase.RvmId,
            Category: newCase.Category,
            Status: "Open",
            Summary: newCase.Summary,
            AssignedTo: null,
            OpenedAtUtc: DateTimeOffset.UtcNow,
            ResolvedAtUtc: null);
        CreatedCases[id] = @case;
        return Task.FromResult(id);
    }
}
