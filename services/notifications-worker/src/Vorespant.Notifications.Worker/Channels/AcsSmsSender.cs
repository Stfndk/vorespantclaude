using Azure;
using Azure.Communication.Sms;
using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Contacts;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.Channels;

/// <summary>
/// Azure Communication Services SMS sender. Looks up the user's phone number via
/// <see cref="IUserContactLookup"/>, truncates the body to SMS limits, and sends via ACS.
/// </summary>
/// <remarks>
/// <para><strong>Stub mode</strong>: activated when <c>ACS_CONNECTION</c> or
/// <c>ACS_SMS_FROM</c> is missing. Logs the send summary and returns success.</para>
/// <para><strong>Sender ID</strong>: the Danish regulator requires an alphanumeric sender ID
/// registered with ACS. Configure via <c>ACS_SMS_FROM</c> (e.g. <c>VORESPANT</c>).</para>
/// <para><strong>Body length</strong>: one SMS part is 160 GSM-7 chars or 70 UCS-2 chars;
/// longer messages are split into multi-part SMS. We cap at 450 chars (≈ 3 parts) to avoid
/// surprise costs and user-experience issues on older handsets.</para>
/// </remarks>
internal sealed class AcsSmsSender : INotificationChannel
{
    private const int MaxBodyLength = 450;

    private readonly ILogger<AcsSmsSender> _logger;
    private readonly IUserContactLookup _contacts;
    private readonly SmsClient? _client;
    private readonly string? _fromSenderId;
    private readonly bool _stubMode;

    public AcsSmsSender(
        ILogger<AcsSmsSender> logger,
        IConfiguration config,
        IUserContactLookup contacts)
    {
        _logger = logger;
        _contacts = contacts;

        var conn = config["ACS_CONNECTION"];
        _fromSenderId = config["ACS_SMS_FROM"];
        _stubMode = string.IsNullOrWhiteSpace(conn) || string.IsNullOrWhiteSpace(_fromSenderId);

        if (!_stubMode)
        {
            _client = new SmsClient(conn);
        }
    }

    /// <inheritdoc />
    public string Name => "sms";

    /// <inheritdoc />
    public async Task<ChannelOutcome> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (_stubMode || _client is null || _fromSenderId is null)
        {
            _logger.LogInformation(
                "[sms/stub] → {ContactId} body={BodyLength}ch category={Category}",
                message.ContactId, message.Body.Length, message.Category);
            return new ChannelOutcome(Name, Sent: true, Reason: "stub");
        }

        var contact = await _contacts.GetAsync(message.ContactId, ct).ConfigureAwait(false);
        if (contact is null || string.IsNullOrWhiteSpace(contact.PhoneE164))
        {
            _logger.LogInformation(
                "No phone on file for {ContactId} — skipping SMS.", message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: "no-phone-on-file");
        }

        if (!contact.PhoneE164.StartsWith('+'))
        {
            _logger.LogWarning(
                "Phone for {ContactId} not in E.164 format — skipping SMS.", message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: "invalid-phone");
        }

        // Format: "[Title]: [body excerpt]" — gives the user context when the notification
        // lands in their messages app without the title being a separate line.
        var body = FormatSmsBody(message.Title, message.Body);

        try
        {
            var response = await _client.SendAsync(
                from: _fromSenderId,
                to: contact.PhoneE164,
                message: body,
                options: new SmsSendOptions(enableDeliveryReport: true)
                {
                    Tag = message.NotificationId,
                },
                cancellationToken: ct).ConfigureAwait(false);

            if (response.Value.Successful)
            {
                _logger.LogInformation(
                    "[sms] → {ContactId} messageId={MessageId} category={Category}",
                    message.ContactId, response.Value.MessageId, message.Category);
                return new ChannelOutcome(Name, Sent: true, Reason: $"acs-{response.Value.MessageId}");
            }

            _logger.LogWarning(
                "ACS SMS send rejected for {ContactId}: {Code} {Msg}",
                message.ContactId, response.Value.HttpStatusCode, response.Value.ErrorMessage);
            return new ChannelOutcome(Name, Sent: false, Reason: $"acs-{response.Value.HttpStatusCode}");
        }
        catch (RequestFailedException ex)
        {
            _logger.LogError(ex,
                "ACS SMS send failed for {ContactId} (status={Status}).", message.ContactId, ex.Status);
            return new ChannelOutcome(Name, Sent: false, Reason: $"acs-{ex.Status}");
        }
    }

    /// <summary>
    /// Concatenates title + body with ellipsis if the combined length exceeds
    /// <see cref="MaxBodyLength"/>. Keeps the title at the front so the user sees the most
    /// important context in a pre-expanded SMS preview.
    /// </summary>
    private static string FormatSmsBody(string title, string body)
    {
        var composed = string.IsNullOrWhiteSpace(title) ? body : $"{title}: {body}";
        if (composed.Length <= MaxBodyLength) return composed;
        return composed[..(MaxBodyLength - 1)] + "…";
    }
}
