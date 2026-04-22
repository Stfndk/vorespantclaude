using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Issues a remote reset against a Tomra RVM. GAP-003 applies: each RVM may
/// consume at most 3 resets per Europe/Copenhagen calendar day. The quota
/// check is atomic — no race condition is possible between concurrent
/// callers because the counter increment and the cap check run in a single
/// SQL statement.
/// </summary>
/// <param name="StoreId">Owning store id. Must be accessible to the caller.</param>
/// <param name="RvmSerial">Tomra serial of the machine to reset.</param>
/// <param name="TriggeringAlarmId">Optional alarm id that prompted the reset — populated when initiated from the alarms list.</param>
/// <param name="ActorUserId">User id pulled from <c>IUserContext</c>.</param>
/// <param name="ActorRole">Caller's role — must be Købmand or above; enforced at the API layer policy.</param>
public sealed record ConfirmRvmResetCommand(
    Guid StoreId,
    string RvmSerial,
    Guid? TriggeringAlarmId,
    Guid ActorUserId,
    string ActorRole) : IRequest<RvmResetDto>;
