# Key Vaults & secret handling — operational guide

Three environment-scoped Key Vaults back every runtime secret. This page is the operational companion to `docs/security/secrets-inventory.md` (which is the catalogue of what's in them).

## Essentials

| Vault | RG | Purge protection | Public network | Lock |
|-------|----|-----------------|---------------|------|
| `kv-vorespant-dev-we` | `rg-vorespant-dev` | On | Disabled | — |
| `kv-vorespant-staging-we` | `rg-vorespant-staging` | On | Disabled | — |
| `kv-vorespant-prod-we` | `rg-vorespant-prod` | On | Disabled | **CanNotDelete** |

- SKU: Standard on all three (no HSM keys yet).
- Soft-delete retention: 90 days.
- Authorization: **Entra RBAC only** — `enableRbacAuthorization: true`, no access policies.
- Diagnostic settings: every vault streams `AuditEvent` + `AzurePolicyEvaluationDetails` to the environment's Log Analytics workspace.

## How Container Apps read secrets

The Container App module (`infra/modules/container-app.bicep`) wires secrets to env vars via Key Vault references:

```bicep
secrets: [
  { name: 'sql-connection',
    keyVaultUrl: '${keyVaultUri}/secrets/Sql-ConnectionString',
    identity: userAssignedIdentityId }
]
```

At container start, the ACA runtime authenticates as the user-assigned MI and resolves the reference. If the MI lacks `Key Vault Secrets User` on the vault, the container fails to start — which is the failure mode we want (fail fast, not silently).

## Writing secrets — from pipelines

GitHub Actions jobs run as the `github-vorespant-{env}` App Registration, which holds `Key Vault Secrets Officer` on its env's vault. Any job that needs to seed a secret can:

```yaml
- uses: azure/login@v2
  with:
    client-id: ${{ vars.AZURE_CLIENT_ID_STAGING }}
    tenant-id: ${{ vars.AZURE_TENANT_ID }}
    subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID_STAGING }}

- run: |
    az keyvault secret set \
      --vault-name kv-vorespant-staging-we \
      --name Sql-ConnectionString \
      --value "Server=..." \
      --content-type "text/plain"
```

## Writing secrets — manual handoff

Three secrets cannot be auto-provisioned and come from external teams:

- `Fcm-ServerKey-*` — DRS Mobile team sends via secured channel
- `Acs-Connection-*` — pulled from Azure Portal ACS resource (platform lead)
- `Dis-ClientSecret-*` — DRS KS/TSG sends via secured channel

Process: platform lead runs `az keyvault secret set` locally after `az login --scope https://vault.azure.net/.default` with their human identity (temporarily in the Secrets Officer group). Sets the value, confirms via `secret show`, removes themselves from the group. Logged in `docs/security/incidents/` if any access happened outside normal flow.

## Never do

- Never **delete** a secret — deleted names can't be reused for 90 days (purge protection). Write a new **version** instead, or use `-Primary` / `-Secondary` rotation.
- Never store secret values in GitHub Secrets. Everything flows through Key Vault at runtime.
- Never commit the seed script's output. The script writes placeholders; real values go in manually.
- Never grant `Key Vault Administrator` to anyone — it allows disabling purge protection retroactively on re-creation (if KV were recreated). Stick to Secrets Officer / Secrets User.

## Runbooks

- `requirements-workspace/architecture/operations/runbooks/rotate-secrets.md` — rotation workflow
- `docs/security/secrets-inventory.md` — catalogue of all secrets and their rotation cadence
- `docs/security/incidents/` — leaked-secret response log

## Related

- `infra/modules/keyvault.bicep` — the module
- `infra/environments/{dev,staging,prod}/main.bicep` — per-env deployment
- `infra/scripts/seed-keyvault.sh` — placeholder seeding (dev + staging)
- `docs/devops/registry.md` — ACR (its own security posture lives there)
