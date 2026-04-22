using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Common;
using Vorespant.Notifications.Worker.Events;
using Vorespant.Notifications.Worker.FanOut;
using Vorespant.Notifications.Worker.Inbox;
using Vorespant.Notifications.Worker.Models;
using Xunit;

namespace Vorespant.Notifications.UnitTests.FanOut;

/// <summary>
/// Behaviour tests for <see cref="EventFanOutService"/>. The orchestration is fully mocked — no
/// SQL, no Service Bus — so we can assert on the exact interactions (how many rows, which
/// NotificationIds, what recipient context).
/// </summary>
public sealed class EventFanOutServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 4, 21, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task FanOut_with_no_recipients_writes_nothing_and_dispatches_nothing()
    {
        var harness = new Harness();
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<string>());

        var inserted = await harness.Sut.FanOutAsync(
            ApprovalEvent(), "approval-events", "MSG-1", CancellationToken.None);

        inserted.Should().Be(0);
        await harness.Inbox.DidNotReceiveWithAnyArgs().UpsertManyAsync(default!, default);
        await harness.DispatchQueue.DidNotReceiveWithAnyArgs().EnqueueAsync(default!, default);
    }

    [Fact]
    public async Task FanOut_writes_one_inbox_row_per_recipient_and_uses_clock_timestamp()
    {
        var harness = new Harness();
        var recipients = new[] { "U-1", "U-2", "U-3" };
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(recipients);
        harness.Inbox
            .UpsertManyAsync(Arg.Any<IReadOnlyList<InboxRow>>(), Arg.Any<CancellationToken>())
            .Returns(3);

        IReadOnlyList<InboxRow>? capturedRows = null;
        await harness.Inbox.UpsertManyAsync(
            Arg.Do<IReadOnlyList<InboxRow>>(rows => capturedRows = rows),
            Arg.Any<CancellationToken>());

        await harness.Sut.FanOutAsync(
            ApprovalEvent(), "approval-events", "MSG-42", CancellationToken.None);

        capturedRows.Should().NotBeNull();
        capturedRows!.Should().HaveCount(3);
        capturedRows.Select(r => r.UserId).Should().BeEquivalentTo(recipients);
        capturedRows.Should().OnlyContain(r => r.SourceTopic == "approval-events");
        capturedRows.Should().OnlyContain(r => r.SourceMessageId == "MSG-42");
        capturedRows.Should().OnlyContain(r => r.Category == NotificationCategory.ApprovalDecision);
        capturedRows.Should().OnlyContain(r => r.CreatedAtUtc == FixedNow);
        capturedRows.Select(r => r.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task FanOut_emits_one_dispatch_message_per_recipient_with_stable_notification_ids()
    {
        var harness = new Harness();
        var recipients = new[] { "U-1", "U-2" };
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(recipients);
        harness.Inbox
            .UpsertManyAsync(Arg.Any<IReadOnlyList<InboxRow>>(), Arg.Any<CancellationToken>())
            .Returns(2);

        var dispatched = new List<NotificationMessage>();
        await harness.DispatchQueue.EnqueueAsync(
            Arg.Do<NotificationMessage>(m => dispatched.Add(m)),
            Arg.Any<CancellationToken>());

        await harness.Sut.FanOutAsync(
            ApprovalEvent(), "approval-events", "MSG-7", CancellationToken.None);

        dispatched.Should().HaveCount(2);
        dispatched.Select(d => d.NotificationId).Should().BeEquivalentTo(new[]
        {
            "approval-events:MSG-7:U-1",
            "approval-events:MSG-7:U-2",
        });
        // The dispatched message carries the GAP-007 Danish preference-category — not the
        // worker's internal enum name — so NotificationDispatcher can look it up directly.
        dispatched.Should().OnlyContain(d => d.Category == "godkendelser");
        dispatched.Should().OnlyContain(d => d.Severity == "info");
        dispatched.Should().OnlyContain(d => d.Data!["sourceTopic"] == "approval-events");
        dispatched.Should().OnlyContain(d => d.Data!["sourceMessageId"] == "MSG-7");
        dispatched.Select(d => d.ContactId).Should().BeEquivalentTo(recipients);
    }

    [Fact]
    public async Task FanOut_returns_inserted_count_from_inbox_writer()
    {
        var harness = new Harness();
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(new[] { "U-1", "U-2", "U-3" });
        harness.Inbox
            .UpsertManyAsync(Arg.Any<IReadOnlyList<InboxRow>>(), Arg.Any<CancellationToken>())
            .Returns(1); // simulate 2-of-3 replay

        var inserted = await harness.Sut.FanOutAsync(
            ApprovalEvent(), "approval-events", "MSG-X", CancellationToken.None);

        inserted.Should().Be(1);
    }

    [Fact]
    public async Task FanOut_calls_inbox_UpsertManyAsync_exactly_once()
    {
        var harness = new Harness();
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(new[] { "U-1", "U-2" });

        await harness.Sut.FanOutAsync(
            ApprovalEvent(), "approval-events", "MSG-1", CancellationToken.None);

        await harness.Inbox
            .Received(1)
            .UpsertManyAsync(Arg.Any<IReadOnlyList<InboxRow>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FanOut_service_case_p1_opts_in_drs_staff_on_recipient_context()
    {
        var harness = new Harness();
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(new[] { "U-1" });

        RecipientContext? capturedContext = null;
        await harness.Recipients.ResolveAsync(
            Arg.Do<RecipientContext>(c => capturedContext = c),
            Arg.Any<CancellationToken>());

        var evt = new DomainEvents.ServiceCaseStateChanged(
            ServiceCaseId: Guid.NewGuid(),
            StoreId: "S-100",
            RvmSerial: "RVM-1",
            RaisedByUserId: "U-1",
            AssignedToUserId: "U-3",
            PreviousStatus: "Open",
            NewStatus: "Escalated",
            Severity: "p1",
            Summary: "Down",
            ChangedAtUtc: DateTimeOffset.UtcNow);

        await harness.Sut.FanOutAsync(evt, "servicecase-events", "MSG-1", CancellationToken.None);

        capturedContext.Should().NotBeNull();
        capturedContext!.EventType.Should().Be("servicecase-state-changed");
        capturedContext.IncludeDrsStaff.Should().BeTrue();
        capturedContext.StoreId.Should().Be("S-100");
        capturedContext.AssignedToUserId.Should().Be("U-3");
    }

    [Fact]
    public async Task FanOut_announcement_forwards_audience_and_opts_in_drs_staff()
    {
        var harness = new Harness();
        harness.Recipients
            .ResolveAsync(Arg.Any<RecipientContext>(), Arg.Any<CancellationToken>())
            .Returns(new[] { "U-1", "U-2" });

        RecipientContext? capturedContext = null;
        await harness.Recipients.ResolveAsync(
            Arg.Do<RecipientContext>(c => capturedContext = c),
            Arg.Any<CancellationToken>());

        var evt = new DomainEvents.AnnouncementPublished(
            AnnouncementId: Guid.NewGuid(),
            Title: "Vedligehold",
            Body: "Systemet går ned kl. 22.",
            Audience: "kobmand,souschef",
            StoreFilter: "S-100",
            Severity: "warning",
            PublishedAtUtc: DateTimeOffset.UtcNow);

        await harness.Sut.FanOutAsync(evt, "announcement-events", "MSG-A", CancellationToken.None);

        capturedContext.Should().NotBeNull();
        capturedContext!.EventType.Should().Be("announcement-published");
        capturedContext.AudienceRoles.Should().Be("kobmand,souschef");
        capturedContext.StoreId.Should().Be("S-100");
        capturedContext.IncludeDrsStaff.Should().BeTrue();
    }

    [Fact]
    public async Task FanOut_unsupported_event_throws_ArgumentException()
    {
        var harness = new Harness();

        var act = () => harness.Sut.FanOutAsync(
            new object(), "unknown-events", "MSG-1", CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    // -------------------------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------------------------

    private static DomainEvents.ApprovalDecided ApprovalEvent() =>
        new(
            ApprovalId: Guid.NewGuid(),
            Subject: "visit",
            SubjectId: Guid.NewGuid(),
            StoreId: "S-100",
            RaisedByUserId: "U-1",
            DecidedByUserId: "U-2",
            Decision: "approved",
            DecisionNote: null,
            DecidedAtUtc: DateTimeOffset.UtcNow);

    private sealed class Harness
    {
        public IRecipientResolver Recipients { get; } = Substitute.For<IRecipientResolver>();
        public IInboxWriter Inbox { get; } = Substitute.For<IInboxWriter>();
        public IDispatchQueue DispatchQueue { get; } = Substitute.For<IDispatchQueue>();
        public IClock Clock { get; }
        public EventFanOutService Sut { get; }

        public Harness()
        {
            Clock = Substitute.For<IClock>();
            Clock.UtcNow.Returns(FixedNow);
            Sut = new EventFanOutService(
                Recipients, Inbox, DispatchQueue, Clock,
                NullLogger<EventFanOutService>.Instance);
        }
    }
}
