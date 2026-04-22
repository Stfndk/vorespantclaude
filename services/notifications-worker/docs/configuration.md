# Configuration

All configuration is loaded from environment variables at startup. Missing optional variables
degrade the worker to its no-op/idle stub modes for local development — the process still starts
cleanly so contributors don't need an Azure subscription to run it.

| Variable | Required | Default | Description |
|----------|----------|---------|-------------|
| `SERVICEBUS_CONNECTION` | No (recommended) | — | Full Service Bus connection string or namespace endpoint. When unset the worker runs in idle-stub mode: topic subscribers wait indefinitely and the dispatch queue drops messages on the floor. Set in production via a Key Vault reference. |
| `SERVICEBUS_NOTIFICATIONS_QUEUE` | No | `notifications` | Name of the Service Bus **queue** that the dispatch pipeline writes to and the channel-dispatch processor reads from. Must match `ServiceBusNotificationProcessor`'s queue. |
| `SERVICEBUS_FOR_SUB_{TOPIC_UPPER}` | No | (uses `SERVICEBUS_CONNECTION`) | Per-topic connection override. Only needed if a topic lives in a separate namespace — not used in standard deployments. |
| `SQL_CONNECTION` | Yes in prod | — | SQL Server connection string for reading recipients and writing inbox rows. Resolved against `vp.UserStoreAccess`, `vp.UserRole`, and `vp.Notification`. In dev / unit tests the factory may not be invoked if the worker stays in no-op mode. |
| `FCM_CREDENTIALS_JSON` | No | — | Firebase Cloud Messaging service-account JSON (used by `FcmPushSender`). Unset ⇒ push sends are logged-only. When set, `FirebaseApp` is initialised lazily on first send and one `Message` is dispatched per active row in `vp.DeviceToken`. |
| `ACS_CONNECTION` | No | — | Azure Communication Services connection string for email + SMS senders. Unset ⇒ email/SMS sends are logged-only. |
| `ACS_EMAIL_FROM` | No (required if `ACS_CONNECTION` set) | — | ACS-verified sender address for outbound email (e.g. `donotreply@mail.vorespant.dk`). Sits alongside `ACS_CONNECTION`: missing either ⇒ email falls back to stub. |
| `ACS_SMS_FROM` | No (required if `ACS_CONNECTION` set) | — | ACS-registered alphanumeric sender ID for SMS (e.g. `VORESPANT`). Missing ⇒ SMS falls back to stub. Must be pre-registered with the Danish SMS regulator. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | No | — | Consumed by `Vorespant.Observability.AddVorespantTelemetry`. |
| `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT` | No | `Production` | Standard ASP.NET Core convention. |

## Key Vault references

In staging and production every secret above is stored in
`kv-vorespant-[env]-we` and surfaced to the Container App via `secretRef`. The Container App
identity is granted `get` + `list` on secrets only. See `infra/modules/container-apps.bicep`.

## Local development

Recommended `.env` / user-secrets for local work:

```
SERVICEBUS_CONNECTION=<local dev namespace or leave unset for no-op>
SQL_CONNECTION=Server=localhost,1433;Database=vorespant;...
```

Without any Azure credentials configured, running `dotnet run --project
src/Vorespant.Notifications.Worker` starts the host with:

- five idle topic subscribers (logging "no SERVICEBUS_CONNECTION, running in idle stub mode"),
- a `NullDispatchQueue` that drops messages,
- the existing channel-dispatch processor in its idle stub mode.

This is intentional: it lets a developer iterate on the codebase and run unit tests without any
cloud dependencies.
