using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Escalates a service case to DRS TSG. Legal transitions are enforced by the
/// aggregate; the handler authorises and persists.
/// </summary>
/// <param name="CaseId">Target case id.</param>
/// <param name="ActorUserId">User id from <c>IUserContext</c>.</param>
/// <param name="ActorRole">Caller role — policy enforced at endpoint layer (DRS or Hovedkontor typical).</param>
/// <param name="Reason">Optional free-text reason — surfaced in the detail view.</param>
public sealed record EscalateServiceCaseCommand(
    Guid CaseId,
    Guid ActorUserId,
    string ActorRole,
    string? Reason) : IRequest<ServiceCaseDto>;
