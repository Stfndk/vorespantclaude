using MediatR;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Profile.Queries;

/// <summary>
/// Read the caller's own profile. Takes no parameters — the identity comes from
/// the ambient <see cref="Vorespant.Application.Ports.IUserContext"/>.
/// Backs <c>GET /api/v1/profile/me</c>.
/// </summary>
public sealed record GetMyProfileQuery : IRequest<UserProfileDto>;
