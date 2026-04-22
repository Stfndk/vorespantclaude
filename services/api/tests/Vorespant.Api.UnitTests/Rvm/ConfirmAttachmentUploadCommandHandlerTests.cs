using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Rvm;
using Vorespant.Storage;
using Xunit;

namespace Vorespant.Api.UnitTests.Rvm;

/// <summary>
/// Unit tests for <see cref="ConfirmAttachmentUploadCommandHandler"/> —
/// covers the authoritative size + MIME re-check, the cross-case blob-path
/// guard, the rogue-blob cleanup path, the idempotent re-confirm path, and
/// the DRS-staff bypass of the store access check.
/// </summary>
public class ConfirmAttachmentUploadCommandHandlerTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly Guid AttachmentId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    private const string AttachmentsContainer = "attachments";

    [Fact]
    public async Task Handle_happy_path_inserts_row_and_returns_dto()
    {
        var (handler, _, attachments, blobs, scope, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(new BlobProperties(250_000, "image/jpeg")));
        attachments.InsertAsync(
                Arg.Any<ServiceCaseAttachment>(),
                Arg.Any<IDbConnection>(),
                Arg.Any<IDbTransaction>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        var dto = await handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "stuck-bottle.jpg"),
            CancellationToken.None);

        dto.Id.Should().Be(AttachmentId);
        dto.ServiceCaseId.Should().Be(CaseId);
        dto.BlobContainer.Should().Be(AttachmentsContainer);
        dto.BlobPath.Should().Be(blobPath);
        dto.ContentType.Should().Be("image/jpeg");
        dto.SizeBytes.Should().Be(250_000);
        dto.OriginalFileName.Should().Be("stuck-bottle.jpg");

        await attachments.Received(1).InsertAsync(
            Arg.Is<ServiceCaseAttachment>(a =>
                a.Id == AttachmentId &&
                a.ServiceCaseId == CaseId &&
                a.BlobPath == blobPath &&
                a.SizeBytes == 250_000),
            Arg.Any<IDbConnection>(),
            Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await blobs.DidNotReceive().DeleteAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_is_idempotent_when_repository_reports_no_row_written()
    {
        // Second confirm call — the unique (container, path) index caused the
        // insert to be a no-op. The handler must still return a clean DTO so
        // the client treats the retry as success.
        var (handler, _, attachments, blobs, scope, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.png";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(new BlobProperties(100_000, "image/png")));
        attachments.InsertAsync(
                Arg.Any<ServiceCaseAttachment>(),
                Arg.Any<IDbConnection>(),
                Arg.Any<IDbTransaction>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(false));

        var dto = await handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "retry.png"),
            CancellationToken.None);

        dto.Id.Should().Be(AttachmentId);
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_rejects_wrong_container()
    {
        var (handler, _, _, blobs, _, _) = Build();

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, "temp", $"{CaseId:D}/x.jpg", "x.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*attachments container*");
        await blobs.DidNotReceive().GetPropertiesAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_rejects_cross_case_blob_path()
    {
        // A user with rights on CaseId tries to confirm a blob that lives
        // under a different case prefix — the path guard must fire before
        // the blob is even probed.
        var (handler, _, _, blobs, _, _) = Build();

        var otherCase = Guid.NewGuid();
        var blobPath = $"{otherCase:D}/{AttachmentId:D}.jpg";

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "forged.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*Blob path must start with*");
        await blobs.DidNotReceive().GetPropertiesAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_throws_404_when_blob_not_found()
    {
        var (handler, _, attachments, blobs, _, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(null));

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "stuck.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage("*upload did not reach storage*");
        await attachments.DidNotReceive().InsertAsync(
            Arg.Any<ServiceCaseAttachment>(),
            Arg.Any<IDbConnection>(),
            Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_deletes_blob_and_throws_when_uploaded_size_exceeds_cap()
    {
        var (handler, _, attachments, blobs, _, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(
                 new BlobProperties(50L * 1024 * 1024, "image/jpeg")));

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "huge.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await blobs.Received(1).DeleteAsync(
            AttachmentsContainer, blobPath, Arg.Any<CancellationToken>());
        await attachments.DidNotReceive().InsertAsync(
            Arg.Any<ServiceCaseAttachment>(),
            Arg.Any<IDbConnection>(),
            Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_deletes_blob_and_throws_when_uploaded_content_type_not_allowed()
    {
        var (handler, _, attachments, blobs, _, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(
                 new BlobProperties(1024, "application/x-msdownload")));

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "trojan.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*not permitted*");
        await blobs.Received(1).DeleteAsync(
            AttachmentsContainer, blobPath, Arg.Any<CancellationToken>());
        await attachments.DidNotReceive().InsertAsync(
            Arg.Any<ServiceCaseAttachment>(),
            Arg.Any<IDbConnection>(),
            Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_swallows_delete_failure_while_reporting_original_error()
    {
        // If the best-effort cleanup call fails we still want the *validation*
        // error to bubble — not a secondary DeleteAsync exception.
        var (handler, _, _, blobs, _, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(
                 new BlobProperties(50L * 1024 * 1024, "image/jpeg")));
        blobs.DeleteAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromException(new InvalidOperationException("storage down")));

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "huge.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Handle_throws_404_when_case_missing()
    {
        var (handler, cases, _, _, _, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(null));

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, $"{CaseId:D}/x.jpg", "x.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_rejects_caller_without_store_access()
    {
        var (handler, _, _, _, _, user) = Build();
        user.CanAccessStore(Arg.Any<string>()).Returns(false);
        user.IsDrsStaff.Returns(false);

        var act = () => handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, $"{CaseId:D}/x.jpg", "x.jpg"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_allows_drs_staff_on_any_store()
    {
        var (handler, _, attachments, blobs, scope, user) = Build();
        user.CanAccessStore(Arg.Any<string>()).Returns(false);
        user.IsDrsStaff.Returns(true);

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.pdf";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(
                 new BlobProperties(5000, "application/pdf")));
        attachments.InsertAsync(
                Arg.Any<ServiceCaseAttachment>(),
                Arg.Any<IDbConnection>(),
                Arg.Any<IDbTransaction>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        var dto = await handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath, "tomra-log.pdf"),
            CancellationToken.None);

        dto.ContentType.Should().Be("application/pdf");
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_sanitises_filename_stripping_directory_components()
    {
        var (handler, _, attachments, blobs, _, _) = Build();

        var blobPath = $"{CaseId:D}/{AttachmentId:D}.jpg";
        blobs.GetPropertiesAsync(AttachmentsContainer, blobPath, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<BlobProperties?>(new BlobProperties(200, "image/jpeg")));
        attachments.InsertAsync(
                Arg.Any<ServiceCaseAttachment>(),
                Arg.Any<IDbConnection>(),
                Arg.Any<IDbTransaction>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        var dto = await handler.Handle(
            new ConfirmAttachmentUploadCommand(
                CaseId, AttachmentId, AttachmentsContainer, blobPath,
                OriginalFileName: @"C:\Users\evil\..\..\stuck-bottle.jpg"),
            CancellationToken.None);

        dto.OriginalFileName.Should().Be("stuck-bottle.jpg");
    }

    // ------------------------------------------------------------------

    private static (ConfirmAttachmentUploadCommandHandler handler,
                    IServiceCaseRepository cases,
                    IServiceCaseAttachmentRepository attachments,
                    IBlobService blobs,
                    IUnitOfWorkScope scope,
                    IUserContext user) Build()
    {
        var cases = Substitute.For<IServiceCaseRepository>();
        var attachments = Substitute.For<IServiceCaseAttachmentRepository>();
        var user = Substitute.For<IUserContext>();
        var blobs = Substitute.For<IBlobService>();
        var uow = Substitute.For<IUnitOfWork>();
        var clock = Substitute.For<IClock>();

        var @case = ServiceCase.Hydrate(
            id: CaseId,
            storeId: StoreId,
            rvmSerial: "VP-1234",
            status: ServiceCaseStatus.Open,
            description: "jam",
            openedByUserId: Guid.NewGuid(),
            assignedToUserId: null,
            tomraTicketId: null,
            reason: null,
            openedAt: Now,
            closedAt: null,
            rowVersion: null);
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(@case));

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        user.IsDrsStaff.Returns(false);
        user.UserId.Returns(Guid.NewGuid().ToString());
        user.Role.Returns(VoresPantRole.Kobmand);

        clock.UtcNow.Returns(Now);

        // Default: insert reports "row written"; override per-test as needed.
        attachments.InsertAsync(
                Arg.Any<ServiceCaseAttachment>(),
                Arg.Any<IDbConnection>(),
                Arg.Any<IDbTransaction>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(true));

        var options = Options.Create(new StorageOptions
        {
            AccountName = "stvorespanttestwe",
            DefaultWriteSasTtl = TimeSpan.FromMinutes(30),
            DefaultReadSasTtl = TimeSpan.FromMinutes(5),
            MaxAttachmentBytes = 20L * 1024 * 1024,
        });

        var handler = new ConfirmAttachmentUploadCommandHandler(
            cases, attachments, user, blobs, uow, clock, options,
            NullLogger<ConfirmAttachmentUploadCommandHandler>.Instance);

        return (handler, cases, attachments, blobs, scope, user);
    }
}
