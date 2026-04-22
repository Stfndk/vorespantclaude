using MediatR;
using Microsoft.Extensions.Logging;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Ports;

namespace Vorespant.Application.Rvm.Queries;

/// <summary>Fetches a single service case by id. Returns <c>null</c> when not found.</summary>
public sealed record GetServiceCaseByIdQuery(Guid CaseId) : IRequest<ServiceCaseDto?>;

/// <summary>Handler for <see cref="GetServiceCaseByIdQuery"/>.</summary>
public sealed class GetServiceCaseByIdQueryHandler : IRequestHandler<GetServiceCaseByIdQuery, ServiceCaseDto?>
{
    private readonly IServiceCaseRepository _cases;
    private readonly IUserContext _user;
    private readonly ILogger<GetServiceCaseByIdQueryHandler> _log;

    public GetServiceCaseByIdQueryHandler(
        IServiceCaseRepository cases,
        IUserContext user,
        ILogger<GetServiceCaseByIdQueryHandler> log)
    {
        _cases = cases ?? throw new ArgumentNullException(nameof(cases));
        _user = user ?? throw new ArgumentNullException(nameof(user));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<ServiceCaseDto?> Handle(GetServiceCaseByIdQuery request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var @case = await _cases.GetByIdAsync(request.CaseId, ct).ConfigureAwait(false);
        if (@case is null) return null;

        if (!_user.IsDrsStaff && !_user.CanAccessStore(@case.StoreId.ToString()))
        {
            _log.LogWarning(
                "User {UserId} attempted to read case {CaseId} on store {StoreId}",
                _user.UserId, @case.Id, @case.StoreId);
            throw new UnauthorizedAccessException($"Caller has no access to case {request.CaseId}");
        }

        return ServiceCaseDto.FromDomain(@case);
    }
}
