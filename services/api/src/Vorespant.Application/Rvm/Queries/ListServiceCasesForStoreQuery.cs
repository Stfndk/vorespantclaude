using MediatR;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Domain.Rvm;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>
/// Lists service cases for a store filtered by the standard tab buckets:
/// "open" (Open|InProgress|Escalated), "resolved" (Resolved), "closed"
/// (Closed|Cancelled), or "all" (no filter). Ordered by OpenedAt descending.
/// </summary>
public sealed record ListServiceCasesForStoreQuery(
    Guid StoreId,
    string Tab = "open",
    int Take = 50) : IRequest<IReadOnlyList<ServiceCaseDto>>;

/// <summary>Handler for <see cref="ListServiceCasesForStoreQuery"/>.</summary>
public sealed class ListServiceCasesForStoreQueryHandler
    : IRequestHandler<ListServiceCasesForStoreQuery, IReadOnlyList<ServiceCaseDto>>
{
    private const int MaxTake = 200;

    private readonly IServiceCaseRepository _cases;
    private readonly IUserContext _user;

    public ListServiceCasesForStoreQueryHandler(IServiceCaseRepository cases, IUserContext user)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _user = user ?? throw new ArgumentNullException(nameof(user));
    }

    public async Task<IReadOnlyList<ServiceCaseDto>> Handle(ListServiceCasesForStoreQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.CanAccessStore(request.StoreId.ToString()))
        {
            throw new UnauthorizedAccessException($"Caller has no access to store {request.StoreId}");
        }

        var take = Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, MaxTake);
        var statuses = MapTab(request.Tab);
        var rows = await _cases.ListForStoreAsync(request.StoreId, statuses, take, ct).ConfigureAwait(false);
        return rows.Select(ServiceCaseDto.FromDomain).ToList();
    }

    // Returns the concrete ServiceCaseStatus[] — CA1859 flags the interface
    // return type here because every arm already constructs a concrete array
    // (or empty array) and the only consumer is the repository call one line
    // above. Exposing the concrete type avoids a virtual-dispatch pass through
    // the IReadOnlyCollection indexer on the hot list-cases path. The method
    // is private; no outside caller is affected.
    private static ServiceCaseStatus[] MapTab(string tab) => (tab?.ToLowerInvariant()) switch
    {
        "open" => new[] { ServiceCaseStatus.Open, ServiceCaseStatus.InProgress, ServiceCaseStatus.Escalated },
        "resolved" => new[] { ServiceCaseStatus.Resolved },
        "closed" => new[] { ServiceCaseStatus.Closed, ServiceCaseStatus.Cancelled },
        "all" or "" or null => Array.Empty<ServiceCaseStatus>(),
        _ => new[] { ServiceCaseStatus.Open, ServiceCaseStatus.InProgress, ServiceCaseStatus.Escalated },
    };
}
