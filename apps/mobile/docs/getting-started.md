# Mobile app — getting started (COMP-001 / TASK-001)

The Vores Pant mobile app is an Expo-managed React Native app targeting iOS
15+ and Android 9+ (API 28+). This doc walks a new engineer through bootstrap,
conventions, and what each piece of the scaffold is for.

## Prerequisites

- Node 20 (matches the `.nvmrc` in the monorepo root)
- `pnpm` 9 (`corepack enable`)
- Expo CLI — no global install needed; always run via `pnpm dlx expo`
- iOS: Xcode 15 + iOS 17 simulator
- Android: Android Studio + an AVD running API 33 or higher
- EAS CLI for build + submit workflows: `pnpm dlx eas-cli`

## Quick start

```bash
# From monorepo root
pnpm --filter @vorespant/mobile install
pnpm --filter @vorespant/mobile start
# then press `i` or `a` to launch the relevant simulator/emulator
```

Type-check and lint:

```bash
pnpm --filter @vorespant/mobile typecheck
pnpm --filter @vorespant/mobile lint
pnpm --filter @vorespant/mobile test
```

## Folder layout

```
apps/mobile/
├── app/                     # File-based Expo Router routes
│   ├── _layout.tsx          # Root layout — Sentry init, React Query, auth guard
│   ├── (auth)/              # Unauthenticated routes (login, MFA)
│   ├── (tabs)/              # Authenticated tab stack
│   └── test/[slug].tsx      # Dev-only deep-link target (vorespant://test/<slug>)
├── components/              # Shared UI — see TASK-002 for the full library
│   └── ui/
├── constants/
│   └── theme.ts             # DRS design tokens — 1:1 with UI/designs/design-system.css
├── hooks/
├── lib/
│   ├── api/client.ts        # fetch wrapper; attaches bearer + correlation id
│   ├── auth/auth-client.ts  # PKCE client skeleton — filled in at TASK-003
│   ├── fonts/load-fonts.ts  # Font loader (Be Vietnam Pro via expo-font)
│   └── telemetry.ts         # Sentry init + breadcrumb helpers
├── stores/
│   └── auth.store.ts        # Zustand store (refresh token in SecureStore,
│                            #   access token in memory only)
├── tests/unit/              # Jest smoke tests
├── app.json                 # Expo config — bundle IDs, permissions, plugins
└── tsconfig.json            # Strict + noUncheckedIndexedAccess + exact optionals
```

## Configuration

Runtime config is surfaced through `app.json → expo.extra`. Values come from
EAS build-time env vars — never commit real DSNs or client IDs.

| Key | Purpose |
|-----|---------|
| `apiBaseUrl` | API base URL. In dev the iOS simulator reaches the host via `http://localhost:5080`; Android emulator uses `http://10.0.2.2:5080`. |
| `environment` | `dev` / `staging` / `production`. Drives `initTelemetry` and the env badge. |
| `msalClientId` | Entra External ID app registration client ID (per env). |
| `msalAuthority` | `https://vorespant.ciamlogin.com/vorespant.onmicrosoft.com`. |
| `sentryDsn` | Mobile Sentry project DSN. Empty string disables telemetry. |

The matching `EXPO_PUBLIC_*` env vars are secondary fallbacks — useful for
hot-reload in Expo Go where `app.json → extra` can't be patched easily.

## TypeScript strictness

`tsconfig.json` enables:
- `strict`
- `noUncheckedIndexedAccess` — array/object access returns `T | undefined`
- `exactOptionalPropertyTypes` — `{ foo?: string }` can't be assigned `foo: undefined`
- `noImplicitOverride` and `noFallthroughCasesInSwitch`

Adjust types, not compiler settings, if you hit friction. The strictness
tiers above are non-negotiable per `implementation/standards/coding-conventions.md`.

## Deep linking

The custom scheme is `vorespant://`. Verify locally:

```bash
# iOS simulator
xcrun simctl openurl booted "vorespant://test/hello"
# Android emulator
adb shell am start -W -a android.intent.action.VIEW -d "vorespant://test/hello"
```

Expected: the app foregrounds and renders "Deep link OK · slug: hello".

## Sentry test

Once `sentryDsn` is populated, run the dev client and trigger an error from
`(auth)/login.tsx`:

```tsx
import { captureError } from "@/lib/telemetry";
captureError(new Error("scaffolding smoke test"), { task: "COMP-001 TASK-001" });
```

The event should appear in the `vorespant-mobile` Sentry project within 30 seconds
with `environment: dev` and a user-ID context set.

## Known follow-ups

- Fonts: `assets/fonts/BeVietnamPro-*.ttf` files are placeholders. Drop the
  real TTFs into `assets/fonts/` and ship. The font loader silently falls
  back to system fonts if they're missing, so the app is not blocked.
- `sentry-expo` plugin config is wired, but the org + project slug need to
  be confirmed by the platform team — see `@sentry/react-native/expo` entry
  in `app.json`.
- `app.json → updates.url` is a placeholder; TASK-007 (EAS release pipeline)
  swaps in the real project ID after the first `eas init`.
- `msalClientId` is empty — populated by TASK-003 via EAS env-var injection
  per environment.
