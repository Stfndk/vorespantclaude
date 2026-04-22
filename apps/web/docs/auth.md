# Authentication

The web portal uses **MSAL.js** against two Entra tenants:

| Persona | Tenant | App registration | Used by |
|---|---|---|---|
| `store` | `vorespant.ciamlogin.com` (External ID / CIAM) | `vorespant-web` | Store employees, Butikschef, Købmand, Distriktchef, Hovedkontor |
| `staff` | `login.microsoftonline.com/dansk-retursystem.dk` (workforce) | `vorespant-web-staff` | DRS Kundeservice (KS), Technical Support Group (TSG), Finance, IT |

Infra-side documentation lives in `vorespant/infra/identity/`.

## File layout

| Concern | Location |
|---|---|
| Config + env var parsing | `src/lib/auth/msal-config.ts` |
| Persona selection + state round-trip | `src/lib/auth/personas.ts` |
| API scope sets | `src/lib/auth/scopes.ts` |
| Singleton MSAL instance per persona | `src/lib/auth/msal-instance.ts` |
| Top-level provider | `src/lib/auth/AuthProvider.tsx` |
| React hooks | `src/lib/auth/use-auth.ts` |
| Client-side route guard | `src/lib/auth/RequireAuth.tsx` |
| JWT claims decoder | `src/lib/auth/token-claims.ts` |
| Silent + redirect token acquisition | `src/lib/auth/acquire-token.ts` |
| Bridge for non-React token consumers | `src/lib/auth/token-bridge.ts` |
| Login page | `app/(auth)/login/page.tsx` |
| Redirect landing | `app/auth-redirect/page.tsx` |
| Onboarding / role-missing landing | `app/onboarding-required/page.tsx` |

## Login flow

```
User clicks "Fortsæt som butik" or "Fortsæt som DRS-medarbejder"
     │
     ▼
useLogin(persona)  ──►  msal.loginRedirect({ scopes, state })
     │
     ▼
Browser navigates to Entra  (MFA, consent, Conditional Access)
     │
     ▼
Entra returns to /auth-redirect#...
     │
     ▼
AuthProvider.useEffect → instance.handleRedirectPromise()
     │
     ├─► sets active account from result
     └─► registers token bridge
     │
     ▼
AuthRedirectPage → decodes state → router.replace(returnUrl || "/")
```

The `state` parameter piggy-backs the persona + returnUrl across the redirect
so nothing has to live in `sessionStorage`. See
`src/lib/auth/personas.ts` for encoding details.

## Token handling

* MSAL cache lives in **sessionStorage** — tab-scoped, does not survive
  browser restarts. Conscious XSS blast-radius trade-off per the task spec.
* Access tokens are acquired on demand by `acquireTokenSilent`, falling
  back to `acquireTokenRedirect` when the cache is empty. The fallback
  navigates away, so callers treat the promise as never-resolving.
* The `token-bridge` module lets `notifications-api.ts` (and future API
  helpers) fetch a token without pulling in React hooks — a small pragmatic
  bridge registered by `AuthProvider` once MSAL has initialised.

## Onboarding guard

`RequireAuth` redirects to `/onboarding-required` when:

* A staff account has zero app roles — they haven't been added to any of
  `DRS_VorespPant_KS/TSG/Finance/IT` groups yet.
* A store account is missing the External ID custom claims (`store_ids` +
  `role`) — their signup profile isn't complete.

The landing page differentiates the copy per persona so the user knows who
to contact (DRS IT ServiceNow for staff, Kundeservice for store).

## Configuration

All env vars are `NEXT_PUBLIC_*`-prefixed so Next.js exposes them to the
browser. The single-tenant legacy variables (`NEXT_PUBLIC_ENTRA_CLIENT_ID`
and `NEXT_PUBLIC_ENTRA_AUTHORITY`) are kept for now as a migration aid and
will be removed when every page uses the persona-aware config.

See `.env.example` for the full list.

## Tests

Run from `apps/web/`:

```bash
npm test -- auth
```

Covers:

* `token-claims.test.ts` — JWT decoding, persona detection, onboarding predicates.
* `msal-config.test.ts` — config factory, env-var validation, scope sets,
  persona state round-trip.
* `RequireAuth.test.tsx` — guard decisions for unauth / unonboarded /
  role-missing / happy path, with mocked `next/navigation` + `@azure/msal-react`.

## Gotchas

1. **Two persona instances must not share a window tab.** MSAL keeps separate
   caches but they share the same `sessionStorage` prefix. Per task spec, the
   login page is the only place both can coexist — everywhere else we mount a
   single `AuthProvider` with the persona for that route group.
2. **`inProgress` race in `auth-redirect`.** MSAL's `inProgress` flag goes
   through `startup → handleRedirect → none` on the return leg. We wait for
   `none` before calling `handleRedirectPromise` again so we don't race the
   provider's own call.
3. **Popup flow is disabled.** Some corporate MDM profiles block popups,
   which silently kills the login. Redirect flow is configured in `msal-config.ts`
   and cannot be overridden from UI code.
4. **id-token claims are advisory.** The claims decoder does not verify the
   signature. Use them for UI routing, never for authorisation decisions —
   those live in APIM + the backend auth middleware.
