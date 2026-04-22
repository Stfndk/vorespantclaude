# Notifications Worker — Deployment

The `vorespant-notifications-worker-[env]-we` Container App is provisioned by
the Bicep templates under `infra/environments/[env]/notifications-worker.bicep`,
which invoke the shared module `infra/modules/container-app-worker.bicep`.

The worker has **no HTTP surface** — it runs as a headless hosted-service host
(`Host.CreateApplicationBuilder`). All work is driven off the Azure Service Bus
`notifications` topic's `notifications-worker` subscription (topology provisioned
by `infra/modules/servicebus.bicep` as part of COMP-012).

## Resource name

| Environment | Container App name                               |
| ----------- | ------------------------------------------------ |
| dev         | `ca-vorespant-notifications-worker-dev-we`       |
| staging     | `ca-vorespant-notifications-worker-staging-we`   |
| prod        | `ca-vorespant-notifications-worker-prod-we`      |

Naming follows the shared module convention: `ca-{product}-{serviceName}-{env}-{region}`.

## Sizing per environment

| Environment | Min | Max | CPU | Memory | Channel posture                              |
| ----------- | --- | --- | --- | ------ | -------------------------------------------- |
| dev         | 1   | 2   | 0.25| 0.5 Gi | All channels in **stub mode** (no KV secrets)|
| staging     | 1   | 3   | 0.5 | 1 Gi   | Real FCM + ACS; senders point at QA inbox    |
| prod        | 2   | 5   | 0.5 | 1 Gi   | Real FCM + ACS; verified live senders        |

Staging and prod share the same per-replica sizing so staging is a faithful
rehearsal of the production burst profile. The replica ceilings differ because
staging traffic is a fraction of prod volume — the min=2 in prod exists so a
single replica restart doesn't briefly pause the queue drain.

## Scale rule — KEDA `azure-servicebus`

The module emits a single custom scale rule:

```
type: azure-servicebus
metadata:
  topicName:         notifications
  subscriptionName:  notifications-worker
  messageCount:      100
  connectionFromEnv: SERVICEBUS_CONNECTION
```

KEDA reads the target message count (`100` unacked messages per replica), divides
by the current backlog reported by Service Bus, and scales replicas up toward the
ceiling. The `SERVICEBUS_CONNECTION` env var is already set on the container by
the shared module; KEDA reads the same secret the application reads.

### Polling cadence — the one gotcha

ACA's `azure-servicebus` scale trigger samples the subscription **every ~30
seconds** by default. That means a sudden burst of 500 messages does **not**
produce a replica spin-up in the same second — expect the first additional
replica at ~30 s, the next at ~60 s, and the full ramp (from min to max under a
sustained load) within ~2 minutes. This is called out in the COMP-006 TASK-003
task spec and repeated here so on-call doesn't interpret the ramp as a bug.

### Scale-to-zero

Disabled in production (`minReplicas: 2`). Enabled in dev and staging via
`minReplicas: 1` — note that this is still *not* scale-to-zero, it's scale-to-one.
We keep one warm replica everywhere so topic leases stay fresh and the first
message after a quiet period doesn't wait for a cold start.

## Secrets wiring

Secrets are resolved from Key Vault at container start via the
`secretRef` / `keyVaultUrl` / `identity` pattern — raw values are never inlined
into the template and never appear in ARM deployment logs. The same worker MI
that the ACA uses for secret resolution also holds Service Bus Data Receiver on
the namespace (role assignment is landed by COMP-012 TASK-001).

| Env var                              | Source                                              | Mode when missing               |
| ------------------------------------ | --------------------------------------------------- | ------------------------------- |
| `SQL_CONNECTION`                     | KV secret `Sql-ConnectionString`                    | required — container won't start|
| `SERVICEBUS_CONNECTION`              | KV secret `ServiceBus-Connection`                   | required — KEDA won't scale     |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | KV secret `ApplicationInsights-ConnectionString` | required                        |
| `SENTRY_DSN`                         | KV secret `Sentry-Dsn-NotificationsWorker`          | optional — Sentry off if empty  |
| `FCM_CREDENTIALS_JSON`               | KV secret `Fcm-CredentialsJson` (configurable name) | push channel runs in **stub mode** |
| `ACS_CONNECTION`                     | KV secret `Acs-Connection` (configurable name)      | email + SMS run in **stub mode** |
| `ACS_EMAIL_FROM`                     | plain env (per-env default)                         | email channel stays in stub mode|
| `ACS_SMS_FROM`                       | plain env (per-env default)                         | SMS channel stays in stub mode  |

The stub-mode check in the code is symmetric across channels: if *either* the
credential or the from-address is missing for a given channel, that channel's
sender stays stubbed and every would-have-sent envelope is logged to
Application Insights as a `Notifications.Stub.{channel}` event. This is why
dev's `main.bicep` leaves both `fcmCredentialsSecretName` and
`acsConnectionSecretName` empty by default — dev runs the full ingestion and
fan-out pipeline with visibility into the envelopes it *would* have sent,
without ever contacting Firebase or ACS.

## Secret seeding order

Before flipping `deployNotificationsWorker` to `true`, all required Key Vault
secrets must exist. Follow this order:

1. Seed `Sql-ConnectionString`, `ServiceBus-Connection`, and
   `ApplicationInsights-ConnectionString` — already done for other Container
   Apps in the env.
2. Seed `Sentry-Dsn-NotificationsWorker` (optional — skip to leave Sentry off).
3. **Staging/prod only**: seed `Fcm-CredentialsJson` with the environment-scoped
   Firebase service-account JSON (staging and prod use distinct Firebase
   projects to keep device-token namespaces isolated).
4. **Staging/prod only**: seed `Acs-Connection` with the ACS connection string
   for the env-scoped Communication Services resource.
5. Confirm the verified sender addresses on the ACS email domain match
   `ACS_EMAIL_FROM`. In staging this is a QA-owned mailbox that does **not**
   forward to live retail partners. Misconfiguration here is the single biggest
   risk in this rollout.
6. Confirm the DK SMS regulator has the sender-id (`VPSTG` in staging,
   `VORESPANT` in prod) registered — otherwise ACS will accept the send but the
   mobile network will strip the sender ID and swap in a generic short code.

## Feature flag flip

Per-environment flag, default `false`:

```bash
az deployment sub create \
  --location westeurope \
  --template-file infra/environments/prod/main.bicep \
  --parameters \
      image_tag=$GIT_SHA \
      deployNotificationsWorker=true \
      containerAppsEnvironmentId=/subscriptions/.../managedEnvironments/cae-vorespant-prod-we \
      notificationsWorkerIdentityId=/subscriptions/.../userAssignedIdentities/id-vorespant-notifications-worker-prod \
      notificationsRegistryServer=crvorespantshared.azurecr.io
```

`containerAppsEnvironmentId`, `notificationsWorkerIdentityId`, and
`notificationsRegistryServer` are required when the flag is `true` — the module
does not default them because the ACA environment is only landed once COMP-005
completes.

## Burst-test acceptance

Defined in COMP-006 TASK-003 acceptance criteria:

> Under a 500-message burst, replicas scale to the maximum within 2 minutes.

Repeatable procedure (run against **staging**, never prod):

1. Confirm baseline: `az containerapp replica list -n ca-vorespant-notifications-worker-staging-we -g rg-vorespant-staging` → expect 1 replica.
2. Emit 1000 envelopes onto `notifications` topic using the seeding script at
   `services/notifications-worker/tools/seed-bursts.sh`. Use the `staging-qa`
   variant so recipients are QA test users.
3. Watch `az monitor metrics list ... --metric Replicas --interval PT30S`
   every 30 s for 5 minutes.
4. Expected pattern: t=0 → 1 replica; t=30 s → 2; t=60 s → 3; t=90 s-120 s → 3
   (staging max); queue drains within ~4 minutes.
5. Confirm backlog returns to zero and replicas scale back to 1 within ~10
   minutes (KEDA cooldown default).
6. Check Application Insights: zero `Notifications.Stub.*` events (real
   senders should have fired for every envelope).

## Rollback

Same approach as the API (`docs/runbooks/rollback-deployment.md`):

```bash
az containerapp update \
  -n ca-vorespant-notifications-worker-prod-we \
  -g rg-vorespant-prod \
  --image crvorespantshared.azurecr.io/notifications-worker:<PREVIOUS_SHA>
```

ACA swaps the image into a new revision and drains the old one — in-flight
messages on the old revision complete their lock before the replica terminates,
so no messages are lost. Rollback target: ≤ 5 minutes from pipeline trigger to
drained old revisions.

## Known limitations

- **KEDA auth is connection-string based**, not Managed Identity. The existing
  API module uses the same pattern — a future hardening pass should migrate
  both to MI-based KEDA auth once ACA's `azure-servicebus` scaler gains stable
  workload-identity support. Until then, `ServiceBus-Connection` is treated as
  a tightly scoped secret: it holds Data Receiver rights only on the
  `notifications` topic's `notifications-worker` subscription, never namespace
  Send or Manage.
- **No HTTP probes.** A wedged worker (process alive but the Service Bus
  processor has stopped draining) is not detected by ACA — it's detected by
  the `notifications-worker backlog over SLA` alert in the COMP-016 Alerts
  module. That alert fires P2 after the backlog exceeds 5000 messages for 10
  minutes and pages the on-call engineer.
- **Service Bus topology drift.** Three topics referenced by the application
  code (`approval-events`, `servicecase-events`, `announcement-events`) are
  not yet provisioned in `modules/servicebus.bicep` — pre-existing drift from
  COMP-012 TASK-001. Until those land, the fan-out service catches the
  `MessagingEntityNotFoundException` and logs a warning but does not fail the
  host startup. Tracked as a separate follow-up on the COMP-012 backlog.
