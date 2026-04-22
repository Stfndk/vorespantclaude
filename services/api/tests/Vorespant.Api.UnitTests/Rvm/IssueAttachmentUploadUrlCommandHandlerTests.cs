using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Rvm;
using Vorespant.Storage;
using Xunit;

namespace Vorespant.Api.UnitTests.Rvm;

/// <summary>
/// Unit tests for <see cref="IssueAttachmentUploadUrlCommandHandler"/> —
/// proves content-type allow-list enforcement, size cap, authZ, and that
/// a SAS URL is minted against the attachments container under a path
/// scoped to the case id.
/// </summary>
public class IssueAttachmentUploadUrlCommandHandlerTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Handle_happy_path_returns_sas_in_attachments_container()
    {
        var (handler, _, blobs, _) = Build();

        var dto = await handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "stuck-bottle.jpg", "image/jpeg", 500_000),
            CancellationToken.None);

        dto.BlobContainer.Should().Be("attachments");
        dto.BlobPath.Should().StartWith($"{CaseId:D}/");
        dto.BlobPath.Should().EndWith(".jpg");
        dto.ContentType.Should().Be("image/jpeg");
        dto.MaxSizeBytes.Should().Be(20L * 1024 * 1024);
        dto.UploadUrl.ToString().Should().StartWith("https://example.com/attachments/");
        dto.ExpiresAt.Should().BeCloseTo(Now.AddMinutes(30), TimeSpan.FromSeconds(1));

        await blobs.Received(1).GenerateWriteSasAsync(
            "attachments",
            Arg.Is<string>(p => p.StartsWith($"{CaseId:D}/", StringComparison.Ordinal)),
            TimeSpan.FromMinutes(30),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_rejects_disallowed_content_type()
    {
        var (handler, _, _, _) = Build();

        var act = () => handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "trojan.exe", "application/x-msdownload", 1024),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*not permitted*");
    }

    [Fact]
    public async Task Handle_rejects_oversized_declared_size()
    {
        var (handler, _, _, _) = Build();

        var act = () => handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "huge.jpg", "image/jpeg", 25L * 1024 * 1024),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Handle_returns_404_style_when_case_missing()
    {
        var (handler, cases, _, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ServiceCase?>(null));

        var act = () => handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "stuck.jpg", "image/jpeg", 1024),
            CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_rejects_caller_without_store_access()
    {
        var (handler, _, _, user) = Build();
        user.CanAccessStore(Arg.Any<string>()).Returns(false);
        user.IsDrsStaff.Returns(false);

        var act = () => handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "stuck.jpg", "image/jpeg", 1024),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_allows_drs_staff_on_any_store()
    {
        var (handler, _, _, user) = Build();
        user.CanAccessStore(Arg.Any<string>()).Returns(false); // staff bypass the store check
        user.IsDrsStaff.Returns(true);

        var dto = await handler.Handle(
            new IssueAttachmentUploadUrlCommand(CaseId, "stuck.pdf", "application/pdf", 1024),
            CancellationToken.None);

        dto.BlobPath.Should().EndWith(".pdf");
    }

    // ------------------------------------------------------------------

    private static (IssueAttachmentUploadUrlCommandHandler handler,
                    IServiceCaseRepository cases,
                    IBlobService blobs,
                    IUserContext user) Build()
    {
        var cases = Substitute.For<IServiceCaseRepository>();
        var user = Substitute.For<IUserContext>();
        var blobs = Substitute.For<IBlobService>();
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
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ServiceCase?>(@case));

        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        user.IsDrsStaff.Returns(false);
        user.UserId.Returns(Guid.NewGuid().ToString());
        user.Role.Returns(VoresPantRole.Kobmand);

        clock.UtcNow.Returns(Now);

        blobs.GenerateWriteSasAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
             .Returns(ci => Task.FromResult(new Uri($"https://example.com/attachments/{ci.ArgAt<string>(1)}?sv=2024&sig=xxx")));

        var options = Options.Create(new StorageOptions
        {
            AccountName = "stvorespanttestwe",
            DefaultWriteSasTtl = TimeSpan.FromMinutes(30),
            DefaultReadSasTtl = TimeSpan.FromMinutes(5),
            MaxAttachmentBytes = 20L * 1024 * 1024,
        });

        var handler = new IssueAttachmentUploadUrlCommandHandler(
            cases, user, blobs, clock, options,
            NullLogger<IssueAttachmentUploadUrlCommandHandler>.Instance);

        return (handler, cases, blobs, user);
    }
}
