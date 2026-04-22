using MediatR;
using Vorespant.Application.Profile.Dtos;

namespace Vorespant.Application.Profile.Commands;

/// <summary>
/// Update the caller's own editable profile fields. All three fields are
/// optional — only the supplied (non-null) fields are written.
/// Backs <c>PATCH /api/v1/profile/me</c>.
/// </summary>
/// <param name="DisplayName">New display name — 1-100 chars. Null to leave unchanged.</param>
/// <param name="PreferredLocale">BCP-47 tag (<c>da-DK</c>, <c>en-GB</c>, <c>en-US</c>). Null to leave unchanged.</param>
/// <param name="DefaultStoreId">New preferred default store id. Must be in the caller's accessible set. Null to leave unchanged.</param>
public sealed record UpdateMyProfileCommand(
    string? DisplayName,
    string? PreferredLocale,
    string? DefaultStoreId) : IRequest<UserProfileDto>;
