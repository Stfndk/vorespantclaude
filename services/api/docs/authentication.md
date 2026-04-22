# Authentication

Two JWT issuers are accepted:

| Scheme | Tenant | Typical caller |
|--------|--------|----------------|
| `VorespantExternal` | Entra External ID (`vorespant.ciamlogin.com`) | Store personas (Flaskedreng, Souschef, Købmand, Distriktchef, Hovedkontor) |
| `VorespantWorkforce` | DRS corporate Entra (`dansk-retursystem.dk`) | DRS staff (KS, TSG) |

A virtual `Vorespant` scheme inspects the incoming token's `iss` claim and forwards to whichever validator matches the authority host. If the token is malformed or its issuer is unknown, the request is forwarded to `VorespantExternal` — which fails it with a 401 and a consistent error shape.

## Audience

Both issuers must emit the audience `api://vorespant-api` (override with `Auth:ExternalTenant:Audience` / `Auth:WorkforceTenant:Audience`). Tokens carrying a different audience are rejected with 401 — see `AuthRejectionTests` in the integration test suite.

## Claims transformation

`VorespantClaimsTransformation` normalises the two issuers' claim shapes onto short names before any policy or handler reads them:

| Short claim | External ID source | Workforce source |
|-------------|-------------------|------------------|
| `persona` | `extension_persona` | `role` or `extension_persona` |
| `store_id` (repeated) | `extension_store_ids` (semicolon-delimited) | repeated `store_id` claims |
| `chain_id` | `extension_chain_id` | `extension_chain_id` |
| `user_id` | `oid` | `oid` / `sub` |

The persona string is lowercased and mapped to the typed `VoresPantRole` enum. A matching `ClaimTypes.Role` claim is added so `.RequireRole(...)` works uniformly across issuers.

## Policies

Defined in `AuthRegistration.AddVorespantAuth`:

- **Default / fallback** — requires an authenticated user under the `Vorespant` multi-scheme. Applies automatically to every endpoint unless `.AllowAnonymous()`.
- **`RequireStore`** — custom requirement handled by `StoreAccessHandler`. The target store id is read from the `storeId` route value and matched against the caller's `store_id` claims. DRS staff bypass the check.
- **`RequireDrsStaff`** — requires role `DrsKs` or `DrsTsg`.
- **`RequireKobmandOrAbove`** — requires Købmand, Distriktchef, Hovedkontor, or DRS staff.

For ad-hoc combinations, `AuthRegistration.RequireAny(params VoresPantRole[] roles)` builds an inline policy.

## Usage

```csharp
group.MapPost("/{storeId}/visits", CreateAsync)
    .RequireAuthorization(AuthRegistration.RequireStorePolicy);
```

Inside handlers, never reach into `ClaimsPrincipal` directly — inject `IUserContext` instead. It exposes `Role`, `StoreIds`, `ChainId`, `IsDrsStaff`, `CanAccessStore(string)`.
