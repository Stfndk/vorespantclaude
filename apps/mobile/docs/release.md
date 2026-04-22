# Mobile release pipeline

Vores Pant ships to the App Store and Google Play via **Expo Application
Services (EAS)**. There are three build profiles and two GitHub Actions
workflows driving them; this document is the operator's manual.

## Profiles (eas.json)

| Profile | Channel | API | Distribution | Built for |
|---------|---------|-----|--------------|-----------|
| `dev` | `dev` | `api-dev.vorespant.dk` | Internal (APK / dev client) | Day-to-day engineering |
| `preview` | `preview` | `api-staging.vorespant.dk` | Internal (APK / TF internal) | QA + stakeholder review on every PR |
| `production` | `production` | `api.vorespant.dk` | Store (AAB / IPA) | Real users via TestFlight + Play internal |

Channel = profile name, so an OTA published to `preview` can never land on a
`production` binary. That invariant is enforced by `expo-updates` at runtime
— a patch with the wrong channel is silently rejected and the current bundle
keeps running.

## Workflows

### `.github/workflows/mobile-build.yml` — PR preview

Triggers on PRs to `main` that touch `apps/mobile/**`.

- Installs deps, runs `tsc --noEmit`, `npm run lint`, `npm test`.
- Calls `eas build --profile preview --platform all --non-interactive --no-wait`.
- Posts a PR comment with the iOS + Android build URLs so QA can install on
  a device as soon as the EAS worker is done (~15–20 min).

### `.github/workflows/mobile-release.yml` — Production + OTA

Three triggers:

1. **Push to `main` touching `apps/mobile/**`** → `release-build` job:
   binary build with `--profile production --platform all --wait`, then
   `eas submit --profile production --platform all --latest`. Drops the
   build into TestFlight (iOS) + Play internal track (Android). Each store
   still has its own review step (TestFlight < 24 h, Play internal < 2 h).

2. **`workflow_dispatch` with `mode=build`** → same as the push trigger.
   Use this for resubmissions after a store rejection when `main` hasn't
   moved.

3. **`workflow_dispatch` with `mode=ota`** → `ota` job:
   `eas update --branch <channel>`. Ship a JS-only patch to an existing
   binary. Respects `runtimeVersion` so a bundle built for SDK 51 can't be
   patched by an SDK 52 update.

## Secrets reference

All secrets live in GitHub Actions repo settings (mobile workflows don't use
Azure Key Vault — EAS authenticates via `EXPO_TOKEN` directly).

| Secret | Used by | Purpose |
|--------|---------|---------|
| `EXPO_TOKEN` | both workflows | Expo robot PAT with build rights |
| `ASC_APP_ID` | release | App Store Connect app id |
| `APPLE_TEAM_ID` | release | Apple Developer team id |
| `APPLE_ASC_API_KEY_CONTENT` | release | P8 key contents, written to `~/.ssh/AuthKey_*.p8` at run-time |
| `APPLE_ASC_API_KEY_ID` | release | `-k` value passed to EAS submit |
| `APPLE_ASC_API_ISSUER_ID` | release | Paired with the key id |
| `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` | release | Raw JSON for the Play service account |
| `MSAL_CLIENT_ID_STORE_STAGING` / `_PROD` | both | Per-env MSAL client id (store tenant) |
| `MSAL_CLIENT_ID_STAFF_STAGING` / `_PROD` | both | Per-env MSAL client id (staff tenant) |
| `SENTRY_DSN_MOBILE_STAGING` / `_PROD` | both | Build-time DSN for Sentry |

## Release playbook

### Regular release
1. Merge the PR to `main`.
2. `mobile-release.yml` triggers automatically. It runs type-check + lint +
   unit tests before spending EAS minutes.
3. The production build takes ~25–40 min depending on queue depth.
4. `eas submit` drops the build into **TestFlight → internal testing** and
   **Play internal track → draft release**.
5. A release manager promotes through TestFlight beta / Play closed testing
   / public rollout via the store consoles — not via GitHub Actions.

### Hotfix OTA
1. Land the JS-only fix on `main`.
2. From Actions → `mobile-release` → **Run workflow** → `mode=ota`,
   `channel=production`, `message=<ticket-ref>`.
3. Users pick up the patch on next cold-start (`checkAutomatically: ON_LOAD`
   in `app.json`). `fallbackToCacheTimeout: 0` means they keep running the
   current bundle if the download fails.

### Roll back an OTA
Publish a fresh OTA with `--branch production` pointing at an older commit
— the rollback is just another update. EAS Update retains revision history
per channel so you can republish a known-good bundle without rebuilding.

### Binary rollback
Revert the problematic commit on `main` → push → `mobile-release.yml` builds
and submits a fresh binary. Store submissions are additive; the older
TestFlight / Play build remains available until manually withdrawn.

## Runtime version policy

`app.json` sets `runtimeVersion.policy = "sdkVersion"`. That means:

- Bumping the Expo SDK (e.g. 51 → 52) automatically increments the runtime
  version, which **invalidates OTA compatibility** — users must update the
  binary.
- Changes inside a single SDK (regular library bumps, JS code changes) keep
  the same runtime version and ship via OTA.

If we ever need to hand-pin the runtime version (e.g. when adding a native
library), switch the policy to `"nativeVersion"` and note the change in an
ADR.

## Security notes

- The `production` profile has `distribution: "store"` so `eas build` refuses
  to produce an APK. You can't accidentally ship an unsigned APK to internal
  testers under the production channel.
- `requireCommit: true` in `eas.json` forces every build to be reproducible
  from a tagged SHA — nobody can push a build from their laptop with
  uncommitted changes.
- `autoIncrement: true` on the production profile increments `ios.buildNumber`
  + `android.versionCode` automatically, avoiding "duplicate build number"
  rejections from the stores.

## What does **not** live in EAS

- **API base URL**, **MSAL client ids**, **Sentry DSN** are resolved from env
  vars at build time (see `eas.json` + `.github/workflows/mobile-release.yml`).
  They are **not** embedded in the git repo.
- **FCM credentials** (`google-services.json`, `GoogleService-Info.plist`)
  live in the EAS project as **build secrets** — set with
  `eas secret:create --name ...` and attached to all profiles.
- **MSAL Android redirect hash** is derived from the signing key EAS uses.
  EAS manages the keystore for us; the public SHA-256 hash goes into the
  Entra app registration, not the repo.

## Troubleshooting

- **"No credentials configured for iOS"** — run `eas credentials` locally;
  the first run prompts for ASC API key + distribution certificate and
  writes them into the EAS project.
- **"Build failed: `expo-notifications` not found"** — a peer-dep check ran
  against the wrong SDK; delete `apps/mobile/node_modules` locally,
  `npm install`, commit the updated lockfile.
- **"OTA patch refused — runtime version mismatch"** — you're trying to
  publish a patch for a runtime the current binary doesn't advertise. Ship
  a new binary first.
