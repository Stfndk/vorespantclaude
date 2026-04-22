# Channel senders

Every `NotificationMessage` pulled from the `notifications` queue is fanned out to up to three
channels in parallel by `NotificationDispatcher`. Each channel is a separate `INotificationChannel`
registered in DI by name (`push` / `email` / `sms`).

## Pipeline per message

```
NotificationMessage
       │
       ▼
NotificationDispatcher.DispatchAsync
       │
       ├─ INotificationPreferencesService.GetAsync(userId, category)
       │     → CategoryEnabled / per-channel flags / severity floor / quiet hours
       │
       ├─ if !CategoryEnabled                  → drop (category-disabled)
       ├─ if severity < MinimumSeverity        → drop (below-severity-floor)
       ├─ if in QuietHours && !critical        → drop (quiet-hours)
       │
       └─ for each enabled channel
             ├─ push  → FcmPushSender   → IDeviceTokenLookup   → FCM batch send
             ├─ email → AcsEmailSender  → IUserContactLookup   → ACS Email
             └─ sms   → AcsSmsSender    → IUserContactLookup   → ACS SMS
```

A single `NotificationMessage` produces one `ChannelOutcome` per attempted channel (or a single
synthetic outcome when the whole message is suppressed at the preference step).

## Push — `FcmPushSender`

Uses the Firebase Admin SDK (`FirebaseAdmin` 3.1.0) to send a batch of messages — one per active
device token. `SendEachAsync` means independent devices succeed and fail independently; the
worker keeps the outcome for logging but never fails the dispatch message because one token on
one device was dead.

| Concern | Behaviour |
|---------|-----------|
| **FirebaseApp lifecycle** | Singleton, lazily initialised on first real send. Credential from `FCM_CREDENTIALS_JSON`. |
| **Device-token lookup** | `IDeviceTokenLookup.GetActiveTokensAsync(userId)` — every row in `vp.DeviceToken` with `RevokedUtc IS NULL`, ordered by last-seen DESC. |
| **Android priority** | `HIGH` for `critical`, `NORMAL` for `info`/`warning`. |
| **iOS priority** | `apns-priority: 10` for `critical`, `5` otherwise. |
| **Revocation** | `Unregistered` / `InvalidArgument` / `SenderIdMismatch` errors soft-revoke the token (`UPDATE vp.DeviceToken SET RevokedUtc = SYSUTCDATETIME()`). Other errors are treated as transient — the message rides the Service Bus redelivery budget. |
| **Data payload** | `notificationId`, `category`, `severity`, plus every non-empty kvp from `NotificationMessage.Data`. The mobile app uses this for deep-linking on tap. |
| **Stub mode** | `FCM_CREDENTIALS_JSON` missing → logs the send summary and returns `Sent=true Reason=stub`. |

## Email — `AcsEmailSender`

Uses `Azure.Communication.Email` 1.0.1. Renders a minimal HTML envelope (title heading +
body paragraph + opt-out footer) around `NotificationMessage.Body`. No tracking pixels, no
remote images — the email is self-contained and print-safe.

| Concern | Behaviour |
|---------|-----------|
| **Contact lookup** | `IUserContactLookup.GetAsync(userId)` — one row from `vp.UserContact`. |
| **No address on file** | Returns `Sent=false Reason=no-email-on-file`. |
| **Malformed address** | Syntax check via `System.Net.Mail.MailAddress` — invalid rows log masked and skip. |
| **Verification gate** | Off by default — sends to unverified addresses. Promote to "verified-only" in production if onboarding policy requires it. |
| **Send mode** | `WaitUntil.Started` — returns as soon as ACS accepts the message. We don't block on the delivery-status poll. |
| **Language** | Body copy is Danish (`lang="da"`) to match the rest of GAP-007. |
| **Stub mode** | `ACS_CONNECTION` or `ACS_EMAIL_FROM` missing → logs and returns `Sent=true Reason=stub`. |

## SMS — `AcsSmsSender`

Uses `Azure.Communication.Sms` 1.0.1.

| Concern | Behaviour |
|---------|-----------|
| **Contact lookup** | `IUserContactLookup.GetAsync(userId)` — same row as email. |
| **Phone format** | Must start with `+` (E.164). Non-E.164 numbers log a warning and skip. |
| **Body composition** | `"{Title}: {Body}"` — title kept at the front so the preview shows the most important context. |
| **Max length** | 450 chars (≈ 3 SMS parts). Longer bodies are truncated with `…` to avoid surprise costs. |
| **Sender ID** | Alphanumeric ID registered with ACS (e.g. `VORESPANT`) — configured via `ACS_SMS_FROM`. |
| **Delivery reports** | `enableDeliveryReport: true` — the ACS `Tag` is set to `NotificationId` so delivery callbacks can be correlated. |
| **Stub mode** | `ACS_CONNECTION` or `ACS_SMS_FROM` missing → logs and returns `Sent=true Reason=stub`. |

## Error handling summary

| Outcome | Meaning | Follow-up |
|---------|---------|-----------|
| `Sent=true Reason=stub` | Channel configured in log-only mode. | None — expected in dev/CI. |
| `Sent=true Reason=sent-to-N-of-M` | Push reached at least one device. | None. |
| `Sent=true Reason=acs-{opId}` | ACS accepted the email/SMS. | Track via operation id for deliverability triage. |
| `Sent=false Reason=no-email-on-file` / `no-phone-on-file` / `no-devices` | User hasn't provided that channel. | Surfaces in the dispatch workbook — no on-call action. |
| `Sent=false Reason=invalid-email` / `invalid-phone` | Bad data in `vp.UserContact`. | Back-office fix — the row should never have passed the API validator. |
| `Sent=false Reason=channel-opted-out` | User toggled this channel off for this category. | None — working as designed. |
| `Sent=false Reason=fcm-{code}` / `acs-{status}` | Provider-side failure. | If persistent, check provider status page; Service Bus will redeliver. |
| `Sent=false Reason=firebase-init-failed` | `FCM_CREDENTIALS_JSON` misconfigured. | Rotate the service-account JSON via the Key Vault secret. |

## Observability

- Every channel logs the contact id and outcome reason on every send — filter by `Channel`
  property in Log Analytics to slice by push/email/sms.
- FCM revocations log at **Information** with the revoked token id and the FCM error code.
- Provider failures (`RequestFailedException` from ACS, `FirebaseMessagingException` from FCM)
  log at **Error** with the full exception so App Insights can group them.
- The `Channel`, `NotificationId`, and `Category` make up the join key between the dispatch
  log and the inbox row.

## Testing

Unit tests in `tests/Vorespant.Notifications.UnitTests/Channels/` exercise stub-mode
short-circuits; live-mode tests rely on provider mocks and run in integration-tests once the
test ACS/FCM credentials are wired into the CI vault.
