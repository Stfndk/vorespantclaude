# User-flow exports

Checked-in JSON exports of the Entra External ID user flows, branding, and banned-password
list. Source-of-truth for anything that isn't fully Bicep-able.

## Files

| File | Purpose |
|------|---------|
| `signup-signin.json` | Primary sign-up + sign-in flow |
| `password-reset.json` | Self-service password reset flow *(export pending)* |
| `profile-edit.json` | Profile edit flow *(export pending)* |
| `staff-invite.json` | Hovedkontor → Købmand invite flow *(export pending)* |
| `branding.json` | Tenant branding (logo, background, colours) *(export pending)* |
| `banned-passwords.txt` | Custom banned-password dictionary (one password per line) *(seed pending)* |

## Sync scripts

- `scripts/export-identity.ps1` — pull current tenant state into these JSON files. Run this
  **after** any portal change so the repo stays authoritative.
- `scripts/sync-identity.ps1` — apply these JSON files to the tenant via Microsoft Graph
  (idempotent PATCH).
- `scripts/diff-identity.ps1` — compares tenant state vs repo; exits non-zero if they
  differ. Runs on every PR.

## What's in `signup-signin.json`

- Bilingual (da-DK primary, en-GB fallback)
- Email + password identity provider
- Six user attributes (`givenName`, `surname`, `email`, `mobilePhone`, `preferredLanguage`,
  plus `role` populated via the custom claims extension)
- Token config: 15-min access, 60-min ID, 30-day absolute / 14-day sliding refresh,
  rotation without grace period
- Password complexity: 12-char min, mixed case + digit required, HIBP breached-password
  check on
- Wired to the `ext_vorespant_claims` token customisation extension so every issued token
  carries `store_ids`, `chain_id`, `role`, `persona`, `locale`

## How to make a change

1. Make the change in the portal (fastest feedback loop).
2. Run `scripts/export-identity.ps1 -FlowId B2C_1A_signup_signin`.
3. Review the diff locally.
4. Commit and open a PR — `scripts/diff-identity.ps1` runs in CI and must pass.

Never edit the `id` field on an existing flow — Entra keys policies by id and renaming
orphans all users already bound to the flow.
