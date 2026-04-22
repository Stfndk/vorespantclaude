using System.Data;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Profile.Commands;
using Vorespant.Application.Profile.Dtos;
using Vorespant.Application.Profile.Ports;
using Vorespant.Application.Profile.Queries;
using Vorespant.Application.Visits.Ports;
using Vorespant.Domain;
using Xunit;

namespace Vorespant.Api.UnitTests.Profile;

/// <summary>
/// Unit tests for <see cref="UpdateMyProfileCommandHandler"/> — covers the
/// DefaultStoreId authZ branch, the KeyNotFoundException propagation, and the
/// transactional-commit happy path.
/// </summary>
public class UpdateMyProfileCommandHandlerTests
{
    private const string UserId = "019db501-0000-0000-0000-000000000002";
    private const string AccessibleStore = "S-100";
    private const string InaccessibleStore = "S-999";

    [Fact]
    public async Task Handle_with_accessible_default_store_commits_and_returns_fresh_profile()
    {
        var (handler, profiles, uow, mediator, _, _, scope) = Build();
        var command = new UpdateMyProfileCommand(
            DisplayName: "Renamed User",
            PreferredLocale: "en-GB",
            DefaultStoreId: AccessibleStore);

        var fresh = SampleDto(UserId, "Renamed User", "en-GB");
        mediator.Send(Arg.Any<GetMyProfileQuery>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(fresh));

        var result = await handler.Handle(command, CancellationToken.None);

        result.Should().BeSameAs(fresh);
        await profiles.Received(1).UpdateEditableFieldsAsync(
            UserId, "Renamed User", "en-GB", AccessibleStore,
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await uow.Received(1).BeginAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_with_inaccessible_default_store_throws_Unauthorized_before_touching_repo()
    {
        var (handler, profiles, uow, _, user, _, _) = Build();
        user.CanAccessStore(InaccessibleStore).Returns(false);

        var command = new UpdateMyProfileCommand(
            DisplayName: null,
            PreferredLocale: null,
            DefaultStoreId: InaccessibleStore);

        var act = () => handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
        await profiles.DidNotReceive().UpdateEditableFieldsAsync(
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await uow.DidNotReceive().BeginAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_propagates_KeyNotFound_from_repo_so_middleware_returns_404()
    {
        var (handler, profiles, _, _, _, _, _) = Build();
        profiles
            .UpdateEditableFieldsAsync(
                Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<string?>(),
                Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new KeyNotFoundException($"User {UserId} not found.")));

        var command = new UpdateMyProfileCommand(
            DisplayName: "Ghost",
            PreferredLocale: null,
            DefaultStoreId: null);

        var act = () => handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_unauthenticated_caller_is_rejected_upfront()
    {
        var (handler, _, _, _, user, _, _) = Build();
        user.IsAuthenticated.Returns(false);

        var command = new UpdateMyProfileCommand(
            DisplayName: "x",
            PreferredLocale: null,
            DefaultStoreId: null);

        var act = () => handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    // ------------------------------------------------------------------

    private static UserProfileDto SampleDto(string userId, string displayName, string locale) => new(
        UserId: userId,
        DisplayName: displayName,
        Email: "user@example.com",
        PreferredLocale: locale,
        Role: VoresPantRole.Kobmand,
        Persona: "kobmand",
        IsDrsStaff: false,
        Stores: Array.Empty<UserStoreDto>(),
        ChainId: null,
        NotificationPreferences: Array.Empty<NotificationPreferenceDto>());

    private static (UpdateMyProfileCommandHandler handler,
                    IUserProfileRepository profiles,
                    IUnitOfWork uow,
                    IMediator mediator,
                    IUserContext user,
                    IDbConnection connection,
                    IUnitOfWorkScope scope) Build()
    {
        var profiles = Substitute.For<IUserProfileRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var mediator = Substitute.For<IMediator>();
        var user = Substitute.For<IUserContext>();

        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);
        user.CanAccessStore(AccessibleStore).Returns(true);
        user.CanAccessStore(InaccessibleStore).Returns(false);

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        var handler = new UpdateMyProfileCommandHandler(
            profiles, uow, user, mediator, NullLogger<UpdateMyProfileCommandHandler>.Instance);
        return (handler, profiles, uow, mediator, user, connection, scope);
    }
}
