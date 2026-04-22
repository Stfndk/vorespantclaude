using MediatR;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Application.Ports;

namespace Vorespant.Application.Approvals.Queries;

/// <summary>
/// Handles <see cref="GetPendingApprovalsQuery"/>. Scopes the query to the
/// caller's accessible stores and clamps the requested limit.
/// </summary>
public sealed class GetPendingApprovalsQueryHandler : IRequestHandler<GetPendingApprovalsQuery, ApprovalListDto>
{
    private const int MaxLimit = 200;
    private const int DefaultLimit = 50;

    private readonly IApprovalRepository _repo;
    private readonly IUserContext _user;

    public GetPendingApprovalsQueryHandler(IApprovalRepository repo, IUserContext user)
    {
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _user = user ?? throw new ArgumentNullException(nameof(user));
    }

    public async Task<ApprovalListDto> Handle(GetPendingApprovalsQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!_user.IsAuthenticated)
        {
            throw new UnauthorizedAccessException("Caller is not authenticated.");
        }

        var limit = request.Limit switch
        {
            <= 0 => DefaultLimit,
            > MaxLimit => MaxLimit,
            _ => request.Limit,
        };

        // DRS workforce see every pending approval across stores. Store
        // personas are restricted to their assigned stores.
        var storeFilter = _user.IsDrsStaff ? null : (IReadOnlyList<string>)_user.StoreIds.ToList();

        var items = await _repo.ListPendingAsync(storeFilter, limit, ct).ConfigureAwait(false);
        var summary = await _repo.GetPendingSummaryAsync(storeFilter, ct).ConfigureAwait(false);
        return new ApprovalListDto(items, summary);
    }
}
