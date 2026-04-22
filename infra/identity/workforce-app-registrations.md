# Workforce-tenant app registrations — DRS staff SSO

> **Scope.** DRS staff (Kundeservice, TSG, Finance, IT) sign into the Vores Pant web
> portal and call the API via their existing `dansk-retursystem.dk` Entra identity.
> Separate tenant from the customer-facing External ID tenant in
> [`external-id-tenant.md`](external-id-tenant.md).

---

## At a glance

| Field | Value |
|-------|-------|
| Tenant | `dansk-retursystem.dk` (existing DRS workforce tenant) |
| Tenant ID | *(public; set as `TenantId-Workforce` in Key Vault to avoid hard-coding)* |
| Issuer URL | `https://login.microsoftonline.com/<tenantid>/v2.0` |
| Change control | Managed by DRS IT. Every change needs a ticket in the DRS-IT Jira queue, lead time 2 business days. |
| Security review | Application Administrator assignments require sign-off from the DRS security lead. |

## Why a second tenant

External ID (CIAM) is purpose-built for customer-facing sign-up/sign-in with social
IDPs, self-service password reset, and branded flows. The DRS workforce tenant is where
staff identities, Conditional Access policies, MFA hardware tokens, and group memberships
already live. Trying to host staff in External ID would mean re-creating that whole
policy stack; trying to host customers in the workforce tenant would break the cost and
access model for DRS IT.

**Dual-tenant is the answer.** APIM resolves which tenant a token came from via the
`iss` claim and applies different validation policies per tenant — see
[COMP-004 APIM JWT policy](../../docs/apim/index.md) *(future task)*.

---

## App registrations (in the workforce tenant)

### `vorespant-web-staff` — SPA client

| Field | Value |
|-------|-------|
| Display name | `Vores Pant — Staff Portal` |
| App type | Single-page application |
| Redirect URIs | `https://staff.vorespant.dk/auth-redirect`, `https://staging.staff.vorespant.dk/auth-redirect`, `http://localhost:3100/auth-redirect` (dev only) |
| Logout URL | `https://staff.vorespant.dk/logout` |
| Implicit flow | **Disabled** — auth-code-with-PKCE only |
| API permissions | `api://vorespant-staff/VorespStaff.KS`, `api://vorespant-staff/VorespStaff.TSG`, `openid`, `profile`, `offline_access` |
| Token version | v2 |

### `vorespant-api-staff` — protected resource

| Field | Value |
|-------|-------|
| Display name | `Vores Pant — Staff API` |
| Application ID URI | `api://vorespant-staff` |
| Exposed scopes | `VorespStaff.KS` (Kundeservice access), `VorespStaff.TSG` (Technical Support Group access) |
| App roles | `KS`, `TSG`, `Finance`, `IT`  — defined in [`app-roles.json`](app-roles.json) |
| Admin consent required | `VorespStaff.KS` = Yes, `VorespStaff.TSG` = Yes |
| Token version | v2 |

Both app registrations are provisioned via Bicep's `Microsoft.Graph` provider from
`infra/identity/appregs.bicep` *(landing with COMP-004)*. The module is a no-op-safe
`PATCH` so re-running doesn't churn the client secrets.

---

## Groups and app-role mapping

Four Entra groups in the workforce tenant, one per app-role. Mapped to app roles via the
`appRoleAssignments` graph resource — cleaner in the token than group claims because the
token carries `roles: ["KS"]` instead of a list of opaque group GUIDs.

| Entra group | Maps to app role | Granted to |
|-------------|------------------|------------|
| `DRS_VorespPant_KS` | `KS` | Kundeservice agents |
| `DRS_VorespPant_TSG` | `TSG` | Technical Support Group engineers |
| `DRS_VorespPant_Finance` | `Finance` | Finance team — read-only report access |
| `DRS_VorespPant_IT` | `IT` | DRS IT — admin panel access |

Group membership is the source of truth. DRS IT adds/removes users from the groups
through their normal JML process — no direct app-role assignment should ever happen. A
compliance check in `scripts/audit-workforce-role-assignments.ps1` runs monthly and
flags any direct assignment that didn't come from a group.

### How app roles end up in the token

1. User signs in → Entra issues a token.
2. Entra checks the user's group memberships against the
   `appRoleAssignments` for `vorespant-api-staff`.
3. Each group membership that matches an app role adds that role to the `roles` claim.
4. The final access token contains `{ "roles": ["KS"] }` (or multiple roles for
   users in multiple groups).
5. APIM's `validate-jwt` policy validates the signature against the workforce-tenant
   issuer; downstream API endpoints authorise by checking the `roles` claim.

---

## Conditional Access

Managed by DRS IT — we don't reshape the baseline. Applicable policies:

- `DRS-CA-RequireMFA-AllApps` — already covers these app registrations by default.
- `DRS-CA-BlockUnmanagedDevices-ProductionApps` — the `vorespant-api-staff` application
  is tagged as Production, so access from BYOD is blocked unless the device is
  Intune-compliant.
- `DRS-CA-SignInFrequency-30d` — re-auth prompt every 30 days (matches refresh-token
  rotation cadence).

---

## Token shape — what the API expects

Sample decoded access token (workforce tenant):

```json
{
  "iss": "https://login.microsoftonline.com/<tenantid>/v2.0",
  "aud": "api://vorespant-staff",
  "sub": "AAAA-BBBB-...",
  "oid": "d7f3a7b0-...",
  "preferred_username": "ks-agent01@dansk-retursystem.dk",
  "name": "Agent Name",
  "roles": ["KS"],
  "scp": "VorespStaff.KS",
  "tid": "<tenantid>",
  "ver": "2.0",
  "exp": 1745078400,
  "iat": 1745074800,
  "nbf": 1745074800
}
```

API endpoints authorise by checking **both** `scp` (scope — the calling app requested
this scope) and `roles` (the user belongs to the right group). The auth middleware in
`Vorespant.Api` (COMP-005 TASK-003) already handles both tenants; the only wiring this
task adds is the second issuer + audience in configuration.

---

## Gotchas

1. **Change-ticket lead time.** Any change in the workforce tenant is a DRS-IT Jira ticket,
   typical SLA 2 business days. Plan accordingly — this is **not** a go-live same-day
   capability.
2. **App Role Assignment requires Application Administrator.** Never ask for tenant-wide
   Application Administrator — scope the assignment to the two app registrations only
   via the `DRS_App_Vorespant_Admin` directory role (created by DRS IT on request).
3. **Group sync lag.** The portal shows group changes instantly, but the token issuer can
   take up to 5 minutes to pick up a new membership. Sign out + sign in after a group
   change to get a fresh token.
4. **Two tenants = two issuer URLs.** APIM must accept tokens from both. A missing
   issuer in the `validate-jwt` policy causes a silent 401 that's hard to trace — the
   APIM tracing guide in `docs/apim/index.md` calls out this diagnostic.
5. **B2B invites not supported on `vorespant-web-staff`.** Our CA policy blocks
   guest accounts from Production apps, so don't rely on B2B to bring in a contractor
   — they need a full DRS identity.

---

## References

- [`app-roles.json`](app-roles.json) — app-role manifest checked into source control
- [`external-id-tenant.md`](external-id-tenant.md) — customer-facing tenant (separate)
- [ADR-004 — External identity](../../architecture/decisions/ADR-004-external-identity.md)
- [COMP-005 TASK-003 — API auth middleware](../../docs/api/auth.md)
- [COMP-004 — APIM](../../docs/apim/index.md) *(future)*
