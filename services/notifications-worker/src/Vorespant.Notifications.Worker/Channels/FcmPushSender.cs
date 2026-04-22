using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Logging;
using Vorespant.Notifications.Worker.Contacts;
using Vorespant.Notifications.Worker.Models;

namespace Vorespant.Notifications.Worker.Channels;

/// <summary>
/// Firebase Cloud Messaging push sender. Fetches every active device token for the recipient,
/// builds one <see cref="FirebaseAdmin.Messaging.Message"/> per token, and calls
/// <see cref="FirebaseMessaging.SendEachAsync(System.Collections.Generic.IEnumerable{FirebaseAdmin.Messaging.Message}, System.Threading.CancellationToken)"/>
/// so independent devices succeed and fail independently.
/// </summary>
/// <remarks>
/// <para><strong>Stub mode</strong>: when <c>FCM_CREDENTIALS_JSON</c> is not configured the
/// sender logs a structured payload and returns success — this is the default for local dev
/// so contributors don't need a Firebase project.</para>
/// <para><strong>FirebaseApp lifecycle</strong>: <see cref="FirebaseApp"/> is a process-level
/// singleton keyed by name. We use the default name (<c>[DEFAULT]</c>) and initialise it lazily
/// on the first real send so a misconfigured dev environment doesn't fail startup.</para>
/// <para><strong>Token hygiene</strong>: FCM reports invalid / unregistered tokens with the
/// <c>registration-token-not-registered</c> or <c>invalid-argument</c> error codes. When seen
/// we revoke the token via <see cref="IDeviceTokenLookup.RevokeTokenAsync"/> so the next send
/// doesn't keep hammering dead devices.</para>
/// </remarks>
internal sealed class FcmPushSender : INotificationChannel
{
    private readonly ILogger<FcmPushSender> _logger;
    private readonly IDeviceTokenLookup _tokens;
    private readonly string? _credentialsJson;
    private readonly object _initLock = new();
    private FirebaseMessaging? _messaging;

    public FcmPushSender(
        ILogger<FcmPushSender> logger,
        IConfiguration config,
        IDeviceTokenLookup tokens)
    {
        _logger = logger;
        _tokens = tokens;
        _credentialsJson = config["FCM_CREDENTIALS_JSON"];
    }

    /// <inheritdoc />
    public string Name => "push";

    /// <summary>
    /// Sends the notification to every active device token for <see cref="NotificationMessage.ContactId"/>.
    /// </summary>
    public async Task<ChannelOutcome> SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_credentialsJson))
        {
            _logger.LogInformation(
                "[push/stub] → {ContactId} title={Title} category={Category} severity={Severity}",
                message.ContactId, message.Title, message.Category, message.Severity);
            return new ChannelOutcome(Name, Sent: true, Reason: "stub");
        }

        var tokens = await _tokens.GetActiveTokensAsync(message.ContactId, ct).ConfigureAwait(false);
        if (tokens.Count == 0)
        {
            _logger.LogInformation(
                "No active device tokens for {ContactId} — skipping push.", message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: "no-devices");
        }

        FirebaseMessaging messaging;
        try
        {
            messaging = GetOrInitMessaging();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialise FirebaseApp — push unavailable this call.");
            return new ChannelOutcome(Name, Sent: false, Reason: "firebase-init-failed");
        }

        var fcmMessages = tokens.Select(t => BuildMessage(message, t.Token)).ToList();

        try
        {
            var batch = await messaging.SendEachAsync(fcmMessages, ct).ConfigureAwait(false);

            // Revoke tokens FCM reports as dead. SendEachAsync preserves ordering so the
            // response index lines up with the token index.
            for (var i = 0; i < batch.Responses.Count; i++)
            {
                var resp = batch.Responses[i];
                if (resp.IsSuccess) continue;

                if (ShouldRevoke(resp.Exception))
                {
                    await _tokens.RevokeTokenAsync(tokens[i].Id, ct).ConfigureAwait(false);
                    _logger.LogInformation(
                        "Revoked dead FCM token {TokenId} ({Platform}) after {ErrorCode}.",
                        tokens[i].Id, tokens[i].Platform,
                        resp.Exception?.MessagingErrorCode);
                }
                else
                {
                    _logger.LogWarning(
                        resp.Exception,
                        "Transient FCM error for {ContactId} token {TokenId} — leaving token active.",
                        message.ContactId, tokens[i].Id);
                }
            }

            var succeeded = batch.SuccessCount > 0;
            return new ChannelOutcome(
                Name,
                Sent: succeeded,
                Reason: succeeded
                    ? $"sent-to-{batch.SuccessCount}-of-{fcmMessages.Count}"
                    : $"all-{fcmMessages.Count}-failed");
        }
        catch (FirebaseMessagingException ex)
        {
            _logger.LogError(ex, "FCM batch send failed for {ContactId}.", message.ContactId);
            return new ChannelOutcome(Name, Sent: false, Reason: $"fcm-{ex.MessagingErrorCode}");
        }
    }

    /// <summary>
    /// Lazily initialises the process-wide <see cref="FirebaseApp"/> instance on first send.
    /// Subsequent calls reuse the cached <see cref="FirebaseMessaging"/> client.
    /// </summary>
    private FirebaseMessaging GetOrInitMessaging()
    {
        if (_messaging is not null) return _messaging;

        lock (_initLock)
        {
            if (_messaging is not null) return _messaging;

            // FirebaseApp.Create is idempotent per-name but not thread-safe during startup —
            // guard both branches (DefaultInstance already exists vs. we create it).
            var app = FirebaseApp.DefaultInstance ?? FirebaseApp.Create(new AppOptions
            {
                Credential = GoogleCredential.FromJson(_credentialsJson),
            });
            _messaging = FirebaseMessaging.GetMessaging(app);
            return _messaging;
        }
    }

    /// <summary>
    /// Builds an FCM <see cref="FirebaseAdmin.Messaging.Message"/>. Keeps the notification body
    /// on the top-level <see cref="FirebaseAdmin.Messaging.Notification"/> field so the
    /// OS-level push UI can render it even when the app is backgrounded, and also copies the
    /// worker's <c>Data</c> dictionary into the FCM data payload so the app can deep-link when
    /// the user taps the notification.
    /// </summary>
    private static Message BuildMessage(NotificationMessage source, string token)
    {
        var data = new Dictionary<string, string>
        {
            ["notificationId"] = source.NotificationId,
            ["category"]       = source.Category,
            ["severity"]       = source.Severity,
        };
        if (source.Data is not null)
        {
            foreach (var kvp in source.Data)
            {
                // Don't let a stray empty string overwrite a meaningful default above.
                if (!string.IsNullOrEmpty(kvp.Value))
                {
                    data[kvp.Key] = kvp.Value;
                }
            }
        }

        return new Message
        {
            Token = token,
            Notification = new Notification
            {
                Title = source.Title,
                Body  = source.Body,
            },
            Data = data,
            // Android priority maps from severity: critical → HIGH so the OS bypasses dozing,
            // others → NORMAL to let the system batch them for battery.
            Android = new AndroidConfig
            {
                Priority = string.Equals(source.Severity, "critical", StringComparison.OrdinalIgnoreCase)
                    ? Priority.High
                    : Priority.Normal,
            },
            // APNs: critical alerts go to the Alert delivery tier on iOS.
            Apns = new ApnsConfig
            {
                Headers = new Dictionary<string, string>
                {
                    ["apns-priority"] = string.Equals(source.Severity, "critical", StringComparison.OrdinalIgnoreCase)
                        ? "10"
                        : "5",
                },
            },
        };
    }

    /// <summary>
    /// Returns <c>true</c> when the FCM error indicates the token is permanently dead.
    /// Transient errors (<c>unavailable</c>, <c>internal</c>, <c>quota-exceeded</c>) are NOT
    /// revoke-worthy — Service Bus redelivery will retry the whole notification.
    /// </summary>
    private static bool ShouldRevoke(FirebaseMessagingException? ex)
    {
        if (ex is null) return false;
        return ex.MessagingErrorCode switch
        {
            MessagingErrorCode.Unregistered => true,
            MessagingErrorCode.InvalidArgument => true,
            MessagingErrorCode.SenderIdMismatch => true,
            _ => false,
        };
    }
}
