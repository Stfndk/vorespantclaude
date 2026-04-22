# Mobile app — configuration

All runtime config is loaded from `app.json → expo.extra` and, for values that
need to survive EAS update packaging, from `EXPO_PUBLIC_*` environment
variables at build time.

| Key (extra) | EAS env var | Required | Default | Description |
|-------------|------------|----------|---------|-------------|
| `apiBaseUrl` | `EXPO_PUBLIC_API_BASE` | Yes | `http://localhost:5080` | API gateway base URL. Per-env: `https://api.vorespant.dk` in prod, `https://api.vorespant-staging.dk` in staging. |
| `environment` | `EXPO_PUBLIC_ENVIRONMENT` | Yes | `dev` | Deployment name. Controls telemetry tagging and the env badge. |
| `msalClientId` | `EXPO_PUBLIC_MSAL_CLIENT_ID` | Yes | — | Entra External ID app registration client ID. Per-env, seeded in EAS secrets from KV. |
| `msalAuthority` | `EXPO_PUBLIC_MSAL_AUTHORITY` | No | `https://vorespant.ciamlogin.com/vorespant.onmicrosoft.com` | Entra External ID tenant authority URL. |
| `sentryDsn` | `EXPO_PUBLIC_SENTRY_DSN` | No | `""` | Sentry project DSN. Empty string disables telemetry in dev. |

## Permissions

| Platform | Permission | Purpose | Configured in |
|----------|------------|---------|---------------|
| iOS | `NSFaceIDUsageDescription` | Biometric unlock for stored refresh tokens | `app.json → ios.infoPlist` |
| iOS | `NSCameraUsageDescription` | Stregkode-scanning for pantkasser (TASK-004) | `app.json → ios.infoPlist` |
| Android | `USE_BIOMETRIC`, `USE_FINGERPRINT` | Biometric unlock | `app.json → android.permissions` |
| Android | `CAMERA` | Barcode scanner | `app.json → android.permissions` |
| Android | `POST_NOTIFICATIONS` | Push-notification opt-in (Android 13+) | `app.json → android.permissions` |

## Secrets management

EAS secrets are the source of truth for client IDs and DSNs at build time.
Seed them per env via:

```bash
eas secret:create --name EXPO_PUBLIC_MSAL_CLIENT_ID --value "<value>" --scope project
```

DSNs and client IDs are already mirrored into the per-env Key Vaults
(`kv-vorespant-{env}-we`); the `mobile-release.yml` workflow fetches them and
calls `eas secret:push` so EAS stays in sync. See TASK-007 for the pipeline.
