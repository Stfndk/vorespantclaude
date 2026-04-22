namespace Vorespant.Application.Content.Dtos;

/// <summary>
/// A CMS-authored guide / article. The clients render the Markdown body with
/// their own typography stack; the role-scope controls who sees it.
/// </summary>
/// <param name="Id">Surrogate identifier.</param>
/// <param name="Slug">Stable, URL-friendly id surfaced in deep links.</param>
/// <param name="Title">Headline, already localised by the editor to da-DK.</param>
/// <param name="Body">Markdown body — clients render with their own renderer.</param>
/// <param name="Category">Free-form topic tag, e.g. "håndtering", "alarmer", "onboarding".</param>
/// <param name="Audience">Comma-separated role tokens (role values from <c>VoresPantRole</c> or "all").</param>
/// <param name="PublishedUtc">When the article became visible to end users.</param>
public sealed record ArticleDto(
    Guid Id,
    string Slug,
    string Title,
    string Body,
    string Category,
    string Audience,
    DateTimeOffset PublishedUtc);

/// <summary>A single frequently-asked-question entry.</summary>
public sealed record FaqDto(
    Guid Id,
    string Question,
    string Answer,
    string Category,
    int SortOrder);

/// <summary>
/// Training video metadata. Media URLs are rendered lazily — clients POST
/// <c>/content/videos/{id}/watch</c> when playback starts so we can track
/// completion on a per-user basis.
/// </summary>
/// <remarks>
/// <c>StreamUrl</c> is a short-lived SAS URL to the blob until COMP-011 swaps
/// in Azure Media Services. When the SAS token is empty, clients should
/// re-fetch the list to get a fresh URL rather than caching the value.
/// </remarks>
public sealed record VideoDto(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string Category,
    string Audience,
    TimeSpan Duration,
    string StreamUrl,
    bool Watched,
    DateTimeOffset PublishedUtc);
