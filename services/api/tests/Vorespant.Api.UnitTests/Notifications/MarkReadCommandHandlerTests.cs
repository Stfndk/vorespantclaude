using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Notifications.Commands;
using Vorespant.Application.Notifications.Ports;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Ports;
using Xunit;

namespace Vorespant.Api.UnitTests.Notifications;

/// <summary>
/// Unit tests for <see cref="MarkReadCommandHandler"/> and
/// <see cref="MarkAllReadCommandHandler"/>. Focuses on transactional commit,
/// idempotence, and the unauthenticated path.
/// </summary>
public class MarkReadCommandHandlerTests
{
    private const string UserId = "019db502-0000-0000-0000-000000000001";
    private static readonly Guid ItemId = Guid.NewGuid();

    [Fact]
    public async Task MarkRead_changes_row_and_commits_transaction()
    {
        var (handler, inbox, _, _, scope) = BuildMarkRead();
        inbox.MarkReadAsync(UserId, ItemId, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(true));

        await handler.Handle(new MarkReadCommand(ItemId), CancellationToken.None);

        await inbox.Received(1).MarkReadAsync(
            UserId, ItemId, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MarkRead_no_op_for_already_read_row_still_commits()
    {
        // Idempotence: repeating "mark read" is legal and must not throw.
        var (handler, inbox, _, _, scope) = BuildMarkRead();
        inbox.MarkReadAsync(UserId, ItemId, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(false));
        inbox.GetUnreadCountAsync(UserId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(3));

        await handler.Handle(new MarkReadCommand(ItemId), CancellationToken.None);

        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MarkRead_unauthenticated_caller_rejected()
    {
        var (handler, _, _, user, _) = BuildMarkRead();
        user.IsAuthenticated.Returns(false);

        var act = () => handler.Handle(new MarkReadCommand(ItemId), CancellationToken.None);
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task MarkAllRead_returns_affected_count()
    {
        var (handler, inbox, _, _, scope) = BuildMarkAll();
        inbox.MarkAllReadAsync(UserId, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(12));

        var affected = await handler.Handle(new MarkAllReadCommand(), CancellationToken.None);

        affected.Should().Be(12);
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MarkAllRead_with_no_unread_returns_zero()
    {
        var (handler, inbox, _, _, scope) = BuildMarkAll();
        inbox.MarkAllReadAsync(UserId, Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(0));

        var affected = await handler.Handle(new MarkAllReadCommand(), CancellationToken.None);

        affected.Should().Be(0);
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------------

    private static (MarkReadCommandHandler handler,
                    INotificationInboxRepository inbox,
                    IUnitOfWork uow,
                    IUserContext user,
                    IUnitOfWorkScope scope) BuildMarkRead()
    {
        var inbox = Substitute.For<INotificationInboxRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var user = Substitute.For<IUserContext>();

        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        var handler = new MarkReadCommandHandler(inbox, uow, user, NullLogger<MarkReadCommandHandler>.Instance);
        return (handler, inbox, uow, user, scope);
    }

    private static (MarkAllReadCommandHandler handler,
                    INotificationInboxRepository inbox,
                    IUnitOfWork uow,
                    IUserContext user,
                    IUnitOfWorkScope scope) BuildMarkAll()
    {
        var inbox = Substitute.For<INotificationInboxRepository>();
        var uow = Substitute.For<IUnitOfWork>();
        var user = Substitute.For<IUserContext>();

        user.IsAuthenticated.Returns(true);
        user.UserId.Returns(UserId);

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        var handler = new MarkAllReadCommandHandler(inbox, uow, user, NullLogger<MarkAllReadCommandHandler>.Instance);
        return (handler, inbox, uow, user, scope);
    }
}
