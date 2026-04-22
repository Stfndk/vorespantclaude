# Mobile auth flow — JRN-010

The mobile app uses Entra External ID (CIAM) with the Authorization Code + PKCE
flow. There is no ROPC path — passwords are only ever entered inside the
Entra hosted login, never captured by the native form. The native screens
handle the shell (splash, login CTA, MFA enrol + challenge) and the React
Native app acts purely as the public OAuth client.

## Flow summary

1. **Cold start / resume.** `_layout.tsx` calls `useAuth.hydrate()` which reads
   the refresh token from `expo-secure-store` (`AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY`).
   While hydrating we render `<SplashView />` (SCR-001) so there is no visible
   gap between the native splash and the first React frame.
2. **Unauthenticated.** With no token the guard redirects to `/(auth)/login`
   (SCR-090). The user enters their email (optional password, forwarded only
   to Entra) and presses "Log ind". We fire `signIn(email)` which opens the
   Entra authorize URL in the system browser via `expo-auth-session`.
3. **Entra hosted login.** The user completes their credentials + MFA inside
   Entra. Entra redirects back to `vorespant://auth/callback?code=...`.
4. **Code exchange.** We POST to `${authority}/oauth2/v2.0/token` with the
   authorization code and the PKCE verifier. On success we persist the
   refresh token in SecureStore and hold the access token + expiry in
   Zustand memory.
5. **Step-up (SCR-091 / SCR-092).** If the API returns `403 mfa_required`
   with `{ sessionId, method, expiresAt }`, the store's
   `pendingMfaChallenge` is set and the guard routes to `/(auth)/mfa-challenge`.
   The user enters the 6-digit code; a successful verify replaces the session
   tokens and clears the challenge.
6. **Refresh.** The API client detects `401 Unauthorized` on protected
   requests, funnels a refresh through `RefreshManager` (single-flight),
   retries the original request once, and redirects to login if the refresh
   token is revoked.

## Files

| File | Purpose |
|------|---------|
| `lib/auth/auth-client.ts` | `signIn()` / `refresh()` / `signOut()` against Entra CIAM endpoints. Owns PKCE + token exchange. |
| `lib/auth/refresh-manager.ts` | Single-flight refresh queue. Every 401 retry goes through `refreshManager.refresh()`. |
| `lib/auth/biometric.ts` | `expo-local-authentication` wrapper. `requireBiometric(reason)` for resume-lock and step-up. |
| `lib/auth/otp.ts` | Pure helpers for the 6-digit OTP input (paste, backspace, countdown formatter). |
| `stores/auth.store.ts` | Zustand store: access/refresh tokens, expiry, MFA flags, biometric toggle, pending challenge, background timestamp. |
| `lib/api/client.ts` | Attaches bearer, generates correlation IDs, handles 401→refresh→retry. |
| `app/_layout.tsx` | Navigation guard + biometric re-prompt after `BIOMETRIC_GRACE_MS`. |
| `app/splash.tsx` | SCR-001 hydration splash. |
| `app/(auth)/login.tsx` | SCR-090. |
| `app/(auth)/mfa-enrol.tsx` | SCR-091. |
| `app/(auth)/mfa-challenge.tsx` | SCR-092. |

## Storage contract

| Key | Store | When written | When read |
|-----|-------|-------------|-----------|
| `vp.auth.refresh` | SecureStore (`AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY`) | On successful token exchange or refresh | On hydrate |
| `vp.auth.userId` | SecureStore | On successful token exchange | On hydrate |
| `vp.auth.expiresAt` | SecureStore | On every access-token update | On hydrate — lets us pre-emptively refresh after resume |
| `vp.auth.mfaEnrolled` | SecureStore | When user finishes MFA enrol | On hydrate (drives the onboarding prompt) |
| `vp.auth.biometricEnabled` | SecureStore | On settings toggle | On hydrate / on resume |
| `vp.auth.token` | *memory only* | Never persisted | N/A |

Access tokens never leave memory. The React Native process dying (swipe-kill)
wipes them; the next launch refreshes on demand using the persisted refresh
token.

## Biometric re-prompt

When the app backgrounds, `AppState.change` listens for `background` /
`inactive` and stores `backgroundedAt = Date.now()`. On `active` we check if
more than `BIOMETRIC_GRACE_MS` (5 min) has elapsed AND `biometricEnabled === true`.
If so we render the splash with label `Låst` and immediately call
`requireBiometric()`. A successful prompt clears the lock; a failed prompt
forces a full `clear()` and bounces the user back to `/(auth)/login`.

## Error copy

| Error kind | Message shown |
|------------|---------------|
| `AUTH_CANCELLED` | (silent — user dismissed the browser) |
| `AUTH_DENIED` | "Forkert e-mail eller adgangskode. Prøv igen." |
| `AUTH_FAILED: ...` | "Noget gik galt. Prøv igen eller kontakt DRS support." |
| `REFRESH_INVALID` | Silent sign-out + nav to login (no toast) |
| MFA 422 | "Forkert kode. Tjek din authenticator-app og prøv igen." |
| MFA 410 | "Koden er udløbet. Tryk på 'Send ny kode' for at få en ny." |

## Configuration

See `docs/configuration.md` for the `extra.msalClientId` / `msalAuthority`
keys and their EAS secret mapping.

## Known gotchas

- **Expo Go does NOT support cert pinning.** The acceptance criterion requires
  cert pinning in production — verified on the EAS `dev-client` build, which
  enables it through the `react-native-ssl-pinning` native module (wired by
  TASK-007 once EAS is configured).
- **SecureStore has a 2 KB limit on iOS.** Refresh tokens from Entra are
  typically ~1.5 KB so we fit comfortably, but guard against splitting across
  multiple keys if the token schema changes in future.
- **AuthRequest.promptAsync requires a browser warmUp** on Android for
  cold-start performance. `expo-web-browser` handles this behind the scenes
  when imported — no action needed at call sites.
