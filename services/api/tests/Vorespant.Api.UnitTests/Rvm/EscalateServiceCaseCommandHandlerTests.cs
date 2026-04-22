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
/// Unit tests for <see cref="EscalateServiceCaseCommandHandler"/> — proves
/// authZ, legal-transition enforcement at the domain edge, and the
/// stale-RowVersion → <c>InvalidOperationException</c> path the middleware
/// maps to 409 <c>concurrency_conflict</c>.
/// </summary>
public class EscalateServiceCaseCommandHandlerTests
{
    private const string Serial = "VP-1234";
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 04, 21, 12, 00, 00, TimeSpan.Zero);

    [Fact]
    public async Task Handle_from_Open_transitions_to_Escalated_and_outboxes_event()
    {
        var (handler, cases, scope, publisher, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(OpenCase()));
        cases.UpdateAsync(Arg.Any<ServiceCase>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(true));

        var dto = await handler.Handle(
            new EscalateServiceCaseCommand(CaseId, ActorId, "kobmand", "no progress"),
            CancellationToken.None);

        dto.Status.Should().Be("escalated");
        await publisher.Received(1).EnqueueAsync(
            EscalateServiceCaseCommandHandler.RvmEventsTopic,
            Arg.Any<ServiceCaseStateChangedEvent>(),
            Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>());
        await scope.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_missing_case_throws_KeyNotFoundException()
    {
        var (handler, cases, _, _, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(null));

        var act = () => handler.Handle(
            new EscalateServiceCaseCommand(CaseId, ActorId, "kobmand", null),
            CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_store_outside_caller_access_and_not_drs_throws_unauthorized()
    {
        var (handler, cases, _, _, user) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(OpenCase()));
        user.IsDrsStaff.Returns(false);
        user.CanAccessStore(Arg.Any<string>()).Returns(false);

        var act = () => handler.Handle(
            new EscalateServiceCaseCommand(CaseId, ActorId, "kobmand", null),
            CancellationToken.None);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Handle_from_terminal_Closed_throws_ServiceCaseStateException()
    {
        var (handler, cases, _, _, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(ClosedCase()));

        var act = () => handler.Handle(
            new EscalateServiceCaseCommand(CaseId, ActorId, "kobmand", null),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ServiceCaseStateException>();
        ex.Which.Code.Should().Be("servicecase_invalid_transition_escalate");
    }

    [Fact]
    public async Task Handle_stale_rowversion_throws_InvalidOperationException()
    {
        var (handler, cases, _, _, _) = Build();
        cases.GetByIdAsync(CaseId, Arg.Any<CancellationToken>())
             .Returns(Task.FromResult<ServiceCase?>(OpenCase()));
        cases.UpdateAsync(Arg.Any<ServiceCase>(), Arg.Any<IDbConnection>(), Arg.Any<IDbTransaction>(), Arg.Any<CancellationToken>())
             .Returns(Task.FromResult(false));

        var act = () => handler.Handle(
            new EscalateServiceCaseCommand(CaseId, ActorId, "kobmand", null),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<InvalidOperationException>();
        ex.Which.Message.Should().Contain("Optimistic-concurrency");
    }

    // ------------------------------------------------------------------

    private static ServiceCase OpenCase()
    {
        var @case = ServiceCase.Hydrate(
            id: CaseId,
            storeId: StoreId,
            rvmSerial: Serial,
            status: ServiceCaseStatus.Open,
            description: "RVM stuck",
            openedByUserId: Guid.NewGuid(),
            assignedToUserId: null,
            tomraTicketId: null,
            reason: null,
            openedAt: Now,
            closedAt: null,
            rowVersion: new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 });
        return @case;
    }

    private static ServiceCase ClosedCase()
    {
        return ServiceCase.Hydrate(
            id: CaseId,
            storeId: StoreId,
            rvmSerial: Serial,
            status: ServiceCaseStatus.Closed,
            description: "RVM stuck",
            openedByUserId: Guid.NewGuid(),
            assignedToUserId: Guid.NewGuid(),
            tomraTicketId: "TOMRA-1",
            reason: "fixed",
            openedAt: Now,
            closedAt: Now.AddHours(2),
            rowVersion: new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 });
    }

    private static (EscalateServiceCaseCommandHandler handler,
                    IServiceCaseRepository cases,
                    IUnitOfWorkScope scope,
                    IMessagePublisher publisher,
                    IUserContext user) Build()
    {
        var cases = Substitute.For<IServiceCaseRepository>();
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
        user.IsDrsStaff.Returns(false);
        user.UserId.Returns(ActorId.ToString());
        user.Role.Returns(VoresPantRole.Kobmand);
        user.Persona.Returns("store");
        clock.UtcNow.Returns(Now);

        var handler = new EscalateServiceCaseCommandHandler(
            cases, uow, publisher, user, clock,
            NullLogger<EscalateServiceCaseCommandHandler>.Instance);
        return (handler, cases, scope, publisher, user);
    }
}
