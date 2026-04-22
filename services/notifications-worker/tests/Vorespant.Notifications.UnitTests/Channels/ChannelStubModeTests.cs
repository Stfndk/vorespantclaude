using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Vorespant.Notifications.Worker.Channels;
using Vorespant.Notifications.Worker.Contacts;
using Vorespant.Notifications.Worker.Models;
using Xunit;

namespace Vorespant.Notifications.UnitTests.Channels;

/// <summary>
/// Verifies that every channel sender falls back to stub mode (log + success) when its
/// configuration secret isn't present. This is the happy path for local dev + CI — the
/// worker must start cleanly on a laptop without any Azure credentials.
/// </summary>
public sealed class ChannelStubModeTests
{
    private static NotificationMessage Msg() => new(
        NotificationId: "topic:msg:U-1",
        ContactId: "U-1",
        Category: "alarmer",
        Severity: "warning",
        Title: "Test",
        Body: "Body",
        Data: null,
        QueuedAtUtc: DateTimeOffset.UtcNow);

    private static IConfiguration EmptyConfig()
        => new ConfigurationBuilder().AddInMemoryCollection().Build();

    [Fact]
    public async Task Fcm_stub_mode_returns_sent_true_without_touching_device_tokens()
    {
        var tokens = Substitute.For<IDeviceTokenLookup>();
        var sut = new FcmPushSender(NullLogger<FcmPushSender>.Instance, EmptyConfig(), tokens);

        var outcome = await sut.SendAsync(Msg(), CancellationToken.None);

        outcome.Channel.Should().Be("push");
        outcome.Sent.Should().BeTrue();
        outcome.Reason.Should().Be("stub");
        await tokens.DidNotReceive().GetActiveTokensAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Email_stub_mode_returns_sent_true_without_touching_contact_lookup()
    {
        var contacts = Substitute.For<IUserContactLookup>();
        var sut = new AcsEmailSender(NullLogger<AcsEmailSender>.Instance, EmptyConfig(), contacts);

        var outcome = await sut.SendAsync(Msg(), CancellationToken.None);

        outcome.Channel.Should().Be("email");
        outcome.Sent.Should().BeTrue();
        outcome.Reason.Should().Be("stub");
        await contacts.DidNotReceive().GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sms_stub_mode_returns_sent_true_without_touching_contact_lookup()
    {
        var contacts = Substitute.For<IUserContactLookup>();
        var sut = new AcsSmsSender(NullLogger<AcsSmsSender>.Instance, EmptyConfig(), contacts);

        var outcome = await sut.SendAsync(Msg(), CancellationToken.None);

        outcome.Channel.Should().Be("sms");
        outcome.Sent.Should().BeTrue();
        outcome.Reason.Should().Be("stub");
        await contacts.DidNotReceive().GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Email_sender_stubs_when_from_address_is_missing_even_if_connection_set()
    {
        // Real connection present but ACS_EMAIL_FROM missing → stub mode. Safety net: we'd
        // rather log-and-skip than have ACS reject every message with "senderAddress missing".
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ACS_CONNECTION"] = "endpoint=https://example.communication.azure.com/;accesskey=abc",
        }).Build();
        var contacts = Substitute.For<IUserContactLookup>();
        var sut = new AcsEmailSender(NullLogger<AcsEmailSender>.Instance, config, contacts);

        var outcome = await sut.SendAsync(Msg(), CancellationToken.None);

        outcome.Sent.Should().BeTrue();
        outcome.Reason.Should().Be("stub");
    }

    [Fact]
    public async Task Sms_sender_stubs_when_sender_id_is_missing_even_if_connection_set()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ACS_CONNECTION"] = "endpoint=https://example.communication.azure.com/;accesskey=abc",
        }).Build();
        var contacts = Substitute.For<IUserContactLookup>();
        var sut = new AcsSmsSender(NullLogger<AcsSmsSender>.Instance, config, contacts);

        var outcome = await sut.SendAsync(Msg(), CancellationToken.None);

        outcome.Sent.Should().BeTrue();
        outcome.Reason.Should().Be("stub");
    }
}
