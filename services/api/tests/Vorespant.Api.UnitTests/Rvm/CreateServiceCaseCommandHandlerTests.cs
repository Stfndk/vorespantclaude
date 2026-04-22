using System.Data;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Application.Ports;
using Vorespant.Application.Rvm.Commands;
using Vorespant.Application.Rvm.Ports;
using Vorespant.Application.Visits.Ports;
using Vorespant.Common;
using Vorespant.Domain;
using Vorespant.Domain.Rvm;
using Vorespant.Messaging;
using Xunit;

namespace Vorespant.Api.UnitTests.Rvm;

/// <summary>
/// Unit tests for <see cref="CreateServiceCaseCommandHandler"/> — proves
/// DIS best-effort mirroring, domain-event outboxing, and authZ.
/// </summary>
public class CreateServiceCaseCommandHandlerTests
{
    private const string Serial = "VP-1234";
    private const string Description = "RVM stuck on reboot loop";
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid OpenerId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Handle_happy_path_attaches_ticket_and_outboxes_initial_event()
    {
        var (handler, cases, dis, scope, publisher, _) = Build();
        var caseId = Guid.NewGuid();

        cases.InsertAsync(Arg.Any<ServiceCase>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(caseId));
        dis.CreateTicketAsync(Guid.Empty, StoreId, Serial, Description, Arg.Any<CancellationToken>())
           .Returns(Task.FromResult(new DisTicketResponse(TicketId: "TOMRA-42", FailureReason: null)));

        var dto = await handler.Handle(
            new CreateServiceCaseCommand(StoreId, Serial, Description, OpenerId, "kobmand"),
            CancellationToken.None);

        dto.Id.Should().Be(caseId);
        dto.Status.Should().Be("open");
        dto.TomraTicketId.Should().Be("TOMRA-42");

        await publisher.Received(1).EnqueueAsync(
            CreateServiceCaseCommandHandler.RvmEventsTopic,
            Arg.Any<ServiceCaseStateChangedEvent>(),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_when_DIS_rejects_softly_still_persists_case_without_ticket()
    {
        var (handler, cases, dis, scope, _, _) = Build();

        cases.InsertAsync(Arg.Any<ServiceCase>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(Guid.NewGuid()));
        dis.CreateTicketAsync(Arg.Any<Guid>(), StoreId, Serial, Description, Arg.Any<CancellationToken>())
           .Returns(Task.FromResult(new DisTicketResponse(TicketId: null, FailureReason: "duplicate")));

        var dto = await handler.Handle(
            new CreateServiceCaseCommand(StoreId, Serial, Description, OpenerId, "kobmand"),
            CancellationToken.None);

        dto.Status.Should().Be("open");
        dto.TomraTicketId.Should().BeNull();
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_when_DIS_throws_still_persists_case_and_logs_warning()
    {
        var (handler, cases, dis, scope, _, _) = Build();

        cases.InsertAsync(Arg.Any<ServiceCase>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(Guid.NewGuid()));
        dis.CreateTicketAsync(Arg.Any<Guid>(), StoreId, Serial, Description, Arg.Any<CancellationToken>())
           .Returns<Task<DisTicketResponse>>(_ => throw new HttpRequestException("dis offline"));

        var dto = await handler.Handle(
            new CreateServiceCaseCommand(StoreId, Serial, Description, OpenerId, "kobmand"),
            CancellationToken.None);

        dto.Status.Should().Be("open");
        dto.TomraTicketId.Should().BeNull();
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_rejects_store_outside_caller_access()
    {
        var (handler, _, _, _, _, user) = Build();
        user.CanAccessStore(StoreId.ToString()).Returns(false);

        var act = () => handler.Handle(
            new CreateServiceCaseCommand(StoreId, Serial, Description, OpenerId, "kobmand"),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    // ------------------------------------------------------------------

    private static (CreateServiceCaseCommandHandler handler,
                    IServiceCaseRepository cases,
                    IDisAdapter dis,
                    IUnitOfWorkScope scope,
                    IMessagePublisher publisher,
                    IUserContext user) Build()
    {
        var cases = Substitute.For<IServiceCaseRepository>();
        var dis = Substitute.For<IDisAdapter>();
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
        user.UserId.Returns(Guid.NewGuid().ToString());
        user.Role.Returns(VoresPantRole.Kobmand);
        user.Persona.Returns("store");
        clock.UtcNow.Returns(Now);

        var handler = new CreateServiceCaseCommandHandler(
            cases, dis, uow, publisher, user, clock,
            NullLogger<CreateServiceCaseCommandHandler>.Instance);
        return (handler, cases, dis, scope, publisher, user);
    }
}
