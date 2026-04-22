using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Visits.Commands;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Visits;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.UnitTests.Visits;

/// <summary>
/// Unit tests for <see cref="CreateVisitCommandHandler"/> — proves the
/// GAP-002 branching and the transactional outbox wiring.
/// </summary>
public class CreateVisitCommandHandlerTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Handle_with_long_lead_time_and_capacity_auto_approves_and_outboxes()
    {
        var (handler, visits, capacity, uow, publisher, _) = Build();
        var scheduledFor = Now.AddHours(72);   // 72h > 48h

        capacity.HasCapacityAsync(StoreId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(true));
        visits.InsertAsync(Arg.Any<Visit>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(ci => Task.FromResult(Guid.NewGuid()));

        var dto = await handler.Handle(new CreateVisitCommand(StoreId, scheduledFor, UserId, Notes: null), CancellationToken.None);

        dto.Status.Should().Be("autoapproved");
        dto.AutoApprovedAt.Should().NotBeNull();

        await visits.Received(1).InsertAsync(Arg.Any<Visit>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        // Two events raised: Requested + AutoApproved — both should land on the outbox
        await publisher.Received(2).EnqueueAsync(
            CreateVisitCommandHandler.VisitEventsTopic,
            Arg.Any<VisitStateChangedEvent>(),
            Arg.Any<IDbConnection>(),
            Arg.Any<IDbTransaction>(),
            Arg.Any<CancellationToken>());
        await uow.Received(1).BeginAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_with_short_lead_time_drops_into_PendingApproval()
    {
        var (handler, visits, capacity, _, _, _) = Build();
        var scheduledFor = Now.AddHours(24);    // 24h < 48h

        capacity.HasCapacityAsync(StoreId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(true));
        visits.InsertAsync(Arg.Any<Visit>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult(Guid.NewGuid()));

        var dto = await handler.Handle(new CreateVisitCommand(StoreId, scheduledFor, UserId, null), CancellationToken.None);

        dto.Status.Should().Be("pendingapproval");
        dto.AutoApprovedAt.Should().BeNull();
        dto.Notes.Should().Contain("48h window");
    }

    [Fact]
    public async Task Handle_with_no_capacity_drops_into_PendingApproval_even_with_long_lead_time()
    {
        var (handler, visits, capacity, _, _, _) = Build();
        var scheduledFor = Now.AddHours(72);

        capacity.HasCapacityAsync(StoreId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(false));
        visits.InsertAsync(Arg.Any<Visit>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
              .Returns(Task.FromResult(Guid.NewGuid()));

        var dto = await handler.Handle(new CreateVisitCommand(StoreId, scheduledFor, UserId, null), CancellationToken.None);

        dto.Status.Should().Be("pendingapproval");
        dto.Notes.Should().Contain("no remaining capacity");
    }

    [Fact]
    public async Task Handle_rejects_store_outside_caller_access()
    {
        var (handler, _, _, _, _, user) = Build();
        user.CanAccessStore(StoreId.ToString()).Returns(false);

        var act = () => handler.Handle(
            new CreateVisitCommand(StoreId, Now.AddHours(72), UserId, null), CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    // ------------------------------------------------------------------

    private static (CreateVisitCommandHandler handler,
                    IVisitRepository visits,
                    IVisitCapacityService capacity,
                    IUnitOfWork uow,
                    IMessagePublisher publisher,
                    IUserContext user) Build()
    {
        var visits = Substitute.For<IVisitRepository>();
        var capacity = Substitute.For<IVisitCapacityService>();
        var uow = Substitute.For<IUnitOfWork>();
        var publisher = Substitute.For<IMessagePublisher>();
        var user = Substitute.For<IUserContext>();
        var clock = Substitute.For<IClock>();

        var scope = Substitute.For<IUnitOfWorkScope>();
        var connection = Substitute.For<IDbConnection>();
        var transaction = Substitute.For<IDbTransaction>();
        scope.Connection.Returns(connection);
        scope.Transaction.Returns(transaction);
        uow.BeginAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(scope));

        user.CanAccessStore(Arg.Any<string>()).Returns(true);
        user.UserId.Returns(UserId.ToString());
        user.Role.Returns(VoresPantRole.Kobmand);
        user.Persona.Returns("store");
        clock.UtcNow.Returns(Now);

        var handler = new CreateVisitCommandHandler(
            visits, capacity, uow, publisher, user, clock, NullLogger<CreateVisitCommandHandler>.Instance);
        return (handler, visits, capacity, uow, publisher, user);
    }
}
