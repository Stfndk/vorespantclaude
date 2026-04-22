using System.Net.Mail;
using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Contacts;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.Channels;

/// <summary>
/// Azure Communication Services email sender. Looks up the user's email via
/// <see cref="IUserContactLookup"/>, renders a minimal HTML envelope around
/// <see cref="NotificationMessage.Body"/>, and sends via ACS with the "Do not wait" status
/// option — we don't block the dispatch loop on ACS's internal retry state.
/// </summary>
/// <remarks>
/// <para><strong>Stub mode</strong>: activated when <c>ACS_CONNECTION</c> or
/// <c>ACS_EMAIL_FROM</c> is missing. Logs a summary and returns success — suitable for local
/// dev and CI.</para>
/// <para><strong>Verification gate</strong>: unverified email addresses are accepted by
/// default. If a downstream environment requires verified-only delivery, front this with an
/// additional check on the <see cref="UserContact.EmailVerified"/> flag.</para>
/// <para><strong>Sender address</strong>: <c>ACS_EMAIL_FROM</c> must be a fully-provisioned
/// sender username on a verified ACS email domain (e.g. <c>donotreply@mail.vorespant.dk</c>).
/// ACS rejects sends from unverified domains at the API layer.</para>
/// </remarks>
internal sealed class AcsEmailSender : INotificationChannel
{
    private readonly ILogger<AcsEmailSender> _logger;
    private readonly IUserContactLookup _contacts;
    private readonly EmailClient? _client;
    private readonly string? _fromAddress;
    private readonly bool _stubMode;

    public AcsEmailSender(
        ILogger<AcsEmailSender> logger,
        IConfiguration config,
        IUserContactLookup contacts)
    {
        _logger = logger;
        _contacts = contacts;

        var conn = config["ACS_CONNECTION"];
        _fromAddress = config["ACS_EMAIL_FROM"];
        _stubMode = string.IsNullOrWhiteSpace(conn) || string.IsNullOrWhiteSpace(_fromAddress);

        if (!_stubMode)
        {
            _client = new EmailClient(conn);
        }
    }

    /// <inheritdoc />
    public string Name => "email";

    /// <inheritdoc />
    public async Task<ChannelOutcome> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (_stubMode || _client is null || _fromAddress is null)
        {
            _logger.LogInformation(
                "[email/stub] → {ContactId} subject={Title} category={Category}",
                message.ContactId, message.Title, message.Category);
            return new ChannelOutcome(Name, Sent: true, Reason: "stub");
        }

        var contact = await _contacts.GetAsync(message.ContactId, ct).ConfigureAwait(false);
        if (contact is null || string.IsNullOrWhiteSpace(contact.Email))
        {
            _logger.LogInformation(
                "No email on file for {ContactId} — skipping email.", message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: "no-email-on-file");
        }

        if (!IsValidEmail(contact.Email))
        {
            _logger.LogWarning(
                "Email {Masked} for {ContactId} failed syntax check — skipping.",
                MaskEmail(contact.Email), message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: "invalid-email");
        }

        var emailMessage = new EmailMessage(
            senderAddress: _fromAddress,
            recipients: new EmailRecipients(new[] { new EmailAddress(contact.Email) }),
            content: new EmailContent(message.Title)
            {
                PlainText = message.Body,
                Html = BuildHtmlBody(message),
            });

        try
        {
            // "DoNotWait" returns as soon as ACS accepts the message — we don't block on the
            // downstream delivery status poll. The worker's SLA is "handed to ACS", not "in the
            // user's inbox".
            var op = await _client.SendAsync(WaitUntil.Started, emailMessage, ct).ConfigureAwait(false);
            _logger.LogInformation(
                "[email] → {ContactId} operationId={OpId} subject={Title}",
                message.ContactId, op.Id, message.Title);
            return new ChannelOutcome(Name, Sent: true, Reason: $"acs-{op.Id}");
        }
        catch (RequestFailedException ex)
        {
            _logger.LogError(ex,
                "ACS email send failed for {ContactId} (status={Status} code={ErrorCode}).",
                message.ContactId, ex.Status, ex.ErrorCode);
            return new ChannelOutcome(Name, Sent: false, Reason: $"acs-{ex.Status}");
        }
    }

    /// <summary>Minimal, accessible HTML envelope — no tracking pixels, no remote images.</summary>
    private static string BuildHtmlBody(NotificationMessage message)
    {
        // Keep it plain and print-safe. ACS allows up to 10 MB but the worker messages are tiny —
        // body is limited to 2000 chars at the source (vp.Notification.Body).
        var escapedTitle = System.Net.WebUtility.HtmlEncode(message.Title);
        var escapedBody  = System.Net.WebUtility.HtmlEncode(message.Body).Replace("\n", "<br>");
        return $"""
            <!DOCTYPE html>
            <html lang="da">
              <head><meta charset="utf-8"><title>{escapedTitle}</title></head>
              <body style="font-family:Arial,sans-serif;color:#222;line-height:1.5;max-width:600px;margin:24px auto;">
                <h1 style="font-size:18px;margin:0 0 12px 0;">{escapedTitle}</h1>
                <div>{escapedBody}</div>
                <p style="color:#888;font-size:11px;margin-top:24px;">
                  Du modtager denne besked fra Vores Pant. Ret dine notifikationspræferencer i appen.
                </p>
              </body>
            </html>
            """;
    }

    private static bool IsValidEmail(string candidate)
    {
        try
        {
            var addr = new MailAddress(candidate);
            return addr.Address == candidate;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Masks an email for log output: <c>s***@example.com</c>.</summary>
    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1) return "***";
        return $"{email[0]}***{email[at..]}";
    }
}
