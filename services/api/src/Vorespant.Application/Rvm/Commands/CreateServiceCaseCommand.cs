using MediatR;
using Vorespant.Application.Rvm.Dtos;

namespace Vorespant.Application.Rvm.Commands;

/// <summary>
/// Opens a new service case against a Tomra RVM. Mirrors the case to Tomra
/// via DIS (non-blocking: the local case is the source of truth; the
/// ticket id is attached when DIS acknowledges).
/// </summary>
public sealed record CreateServiceCaseCommand(
    Guid StoreId,
    string RvmSerial,
    string Description,
    Guid OpenedByUserId,
    string? ActorRole) : IRequest<ServiceCaseDto>;
