using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Dtos;
using Vorespant.Application.Rvm.Queries;

namespace Vorespant.Api.Modules.Cases;

/// <summary>
/// Attachment endpoints for a single service case. The flow is:
/// <list type="number">
///   <item>Client calls <c>POST /api/v1/cases/{id}/attachments/upload-url</c>
///         with filename + content-type + declared size. API returns a short-lived
///         write SAS URL, the blob path to upload to, and a server-minted id.</item>
///   <item>Client performs an <c>HTTP PUT</c> of the bytes directly to the
///         SAS URL (compute never sees the payload).</item>
///   <item>Client calls <c>POST /api/v1/cases/{id}/attachments/confirm</c> with
///         the blob path. API queries storage for the actual size + MIME,
///         re-validates, and inserts the ledger row.</item>
///   <item>Client calls <c>GET /api/v1/cases/{id}/attachments</c> to list the
///         case's attachments (read-SAS URLs are issued on demand by the
///         read endpoint in a future task).</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>
/// Authorisation mirrors the parent case (<see cref="CasesEndpoints"/>):
/// store users must own the case's store, DRS staff bypass. Validation errors
/// surface through <c>GlobalExceptionMiddleware</c> as 400/401/404 with the
/// standard problem payload.
/// </para>
/// <para>
/// The upload-url endpoint accepts a declared size so the API can fast-fail
/// at 20 MB; the confirm endpoint performs the authoritative size check
/// against the blob server-side. CORS for the storage account is configured
/// by <c>storage.bicep</c> (TASK-001) to allow the web + mobile origins.
/// </para>
/// </remarks>
public static class UploadAttachmentEndpoint
{
    /// <summary>Hard cap surfaced to clients; single source of truth is <c>StorageOptions</c>.</summary>
    public const long MaxAttachmentBytes = 20L * 1024 * 1024;

    public static void Map(RouteGroupBuilder casesGroup)
    {
        var attachments = casesGroup.MapGroup("/{id:guid}/attachments")
            .WithTags("Cases.Attachments");

        attachments.MapPost("/upload-url", IssueUploadUrl)
            .WithName("IssueCaseAttachmentUploadUrl")
            .Produces<AttachmentUploadUrlDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        attachments.MapPost("/confirm", ConfirmUpload)
            .WithName("ConfirmCaseAttachmentUpload")
            .Produces<ServiceCaseAttachmentDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        attachments.MapGet("/", ListAttachments)
            .WithName("ListCaseAttachments")
            .Produces<IReadOnlyList<ServiceCaseAttachmentDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Created<AttachmentUploadUrlDto>> IssueUploadUrl(
        Guid id,
        [FromBody] IssueUploadUrlRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);

        var dto = await mediator.Send(new IssueAttachmentUploadUrlCommand(
            CaseId: id,
            OriginalFileName: body.FileName,
            ContentType: body.ContentType,
            SizeBytes: body.SizeBytes), ct);

        return TypedResults.Created(
            $"/api/v1/cases/{id}/attachments/{dto.AttachmentId}",
            dto);
    }

    private static async Task<Created<ServiceCaseAttachmentDto>> ConfirmUpload(
        Guid id,
        [FromBody] ConfirmUploadRequest body,
        IMediator mediator,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);

        var dto = await mediator.Send(new ConfirmAttachmentUploadCommand(
            CaseId: id,
            AttachmentId: body.AttachmentId,
            BlobContainer: body.BlobContainer,
            BlobPath: body.BlobPath,
            OriginalFileName: body.FileName), ct);

        return TypedResults.Created(
            $"/api/v1/cases/{id}/attachments/{dto.Id}",
            dto);
    }

    private static async Task<Ok<IReadOnlyList<ServiceCaseAttachmentDto>>> ListAttachments(
        Guid id,
        IMediator mediator,
        CancellationToken ct)
    {
        var items = await mediator.Send(new ListServiceCaseAttachmentsQuery(id), ct);
        return TypedResults.Ok(items);
    }

    // ---- Request bodies ----

    /// <summary>
    /// Request body for <c>POST /cases/{id}/attachments/upload-url</c>.
    /// <paramref name="SizeBytes"/> is advisory — the confirm endpoint
    /// performs the authoritative size check.
    /// </summary>
    public sealed record IssueUploadUrlRequest(
        string FileName,
        string ContentType,
        long SizeBytes);

    /// <summary>
    /// Request body for <c>POST /cases/{id}/attachments/confirm</c>.
    /// Carries the values returned from the upload-url endpoint.
    /// </summary>
    public sealed record ConfirmUploadRequest(
        Guid AttachmentId,
        string BlobContainer,
        string BlobPath,
        string FileName);
}
