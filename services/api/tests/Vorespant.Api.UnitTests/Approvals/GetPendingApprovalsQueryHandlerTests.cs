using FluentAssertions;
using NSubstitute;
using Vorespant.Application.Approvals.Dtos;
using Vorespant.Application.Approvals.Ports;
using Vorespant.Application.Approvals.Queries;
using Vorespant.Application.Ports;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Approvals;

/// <summary>
/// Verifies the authZ scoping and limit clamping in
/// <see cref="GetPendingApprovalsQueryHandler"/>.
/// </summary>
public class GetPendingApprovalsQueryHandlerTests
{
    private static (GetPendingApprovalsQueryHandler handler,
                    IApprovalRepository repo,
                    IUserContext user) Build()
    {
        var repo = Substitute.For<IApprovalRepository>();
        var user = Substitute.For<IUserContext>();
        user.IsAuthenticated.Returns(true);

        repo.ListPendingAsync(Arg.Any<IReadOnlyList<string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ApprovalDto>>(Array.Empty<ApprovalDto>()));
        repo.GetPendingSummaryAsync(Arg.Any<IReadOnlyList<string>?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ApprovalSummaryDto(0, null)));

        return (new GetPendingApprovalsQueryHandler(repo, user), repo, user);
    }

    [Fact]
    public async Task Unauthenticated_caller_is_rejected()
    {
        var (handler, _, user) = Build();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(new GetPendingApprovalsQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task DRS_staff_passes_null_store_filter_for_global_visibility()
    {
        var (handler, repo, user) = Build();
        user.IsDrsStaff.Returns(true);
        user.Role.Returns(VoresPantRole.DrsKs);
        user.StoreIds.Returns((IReadOnlyList<string>)Array.Empty<string>());

        await handler.Handle(new GetPendingApprovalsQuery(Limit: 10), CancellationToken.None);

        await repo.Received(1).ListPendingAsync(null, 10, Arg.Any<CancellationToken>());
        await repo.Received(1).GetPendingSummaryAsync(null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Store_user_passes_their_own_store_set_as_filter()
    {
        var (handler, repo, user) = Build();
        user.IsDrsStaff.Returns(false);
        user.Role.Returns(VoresPantRole.Kobmand);
        user.StoreIds.Returns((IReadOnlyList<string>)new[] { "1001", "1002" });

        await handler.Handle(new GetPendingApprovalsQuery(Limit: 25), CancellationToken.None);

        await repo.Received(1).ListPendingAsync(
            Arg.Is<IReadOnlyList<string>?>(list => list != null && list.SequenceEqual(new[] { "1001", "1002" })),
            25,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Zero_or_negative_limit_is_clamped_to_default_50()
    {
        var (handler, repo, user) = Build();
        user.IsDrsStaff.Returns(true);
        user.StoreIds.Returns((IReadOnlyList<string>)Array.Empty<string>());

        await handler.Handle(new GetPendingApprovalsQuery(Limit: 0), CancellationToken.None);

        await repo.Received(1).ListPendingAsync(Arg.Any<IReadOnlyList<string>?>(), 50, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Excessive_limit_is_clamped_to_ceiling_200()
    {
        var (handler, repo, user) = Build();
        user.IsDrsStaff.Returns(true);
        user.StoreIds.Returns((IReadOnlyList<string>)Array.Empty<string>());

        await handler.Handle(new GetPendingApprovalsQuery(Limit: 1_000), CancellationToken.None);

        await repo.Received(1).ListPendingAsync(Arg.Any<IReadOnlyList<string>?>(), 200, Arg.Any<CancellationToken>());
    }
}
