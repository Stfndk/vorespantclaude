namespace Vorespant.Dis.Application.Facades;

/// <summary>
/// Facade over Zylinc contact-centre platform: cases, calls, tickets raised against RVM incidents.
/// Stubbed sample data until DIS contract is published.
/// </summary>
public interface IZylincFacade
{
    Task<IReadOnlyList<ZylincCase>> GetOpenCasesForStoreAsync(string storeId, CancellationToken ct = default);
    Task<ZylincCase?> GetCaseAsync(string caseId, CancellationToken ct = default);
    Task<string> CreateCaseAsync(NewZylincCase newCase, CancellationToken ct = default);
}

public sealed record ZylincCase(
    string Id,
    string StoreId,
    string? RvmId,
    string Category,
    string Status,
    string Summary,
    string? AssignedTo,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ResolvedAtUtc);

public sealed record NewZylincCase(string StoreId, string? RvmId, string Category, string Summary, string Reporter);
