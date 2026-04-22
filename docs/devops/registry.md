# Container Registry — `crvorespantshared`

A single Premium ACR serves **all three environments**. Promotion happens by tag, not by image copy. This page is the source of truth for how the registry behaves and how to interact with it.

## Essentials

| Property | Value |
|----------|-------|
| Resource name | `crvorespantshared` |
| Login server | `crvorespantshared.azurecr.io` |
| SKU | Premium |
| Primary region | West Europe |
| Replica region | North Europe (DR) |
| Admin user | **Disabled** — RBAC + WIF only |
| Public network access | **Disabled** — pull via private endpoint |
| Content trust | **Enabled** (Notary) |
| Soft-delete retention | 90 days |
| Resource group | `rg-vorespant-shared` |
| CanNotDelete lock | Yes |
| Monthly budget | €100 (alerts at 80% actual, 100% forecast) |

Everything is defined in `infra/modules/acr.bicep` + `infra/environments/shared/main.bicep`. Never click-ops against this registry — PRs only.

## Tagging & promotion

Tags are the deployment unit. The same image flows dev → staging → production without ever being rebuilt.

| Stage | Tag pattern | Example |
|-------|------------|---------|
| CI build (every merge) | `{sha7}` | `crvorespantshared.azurecr.io/api:a1b2c3d` |
| Staging deploy (auto) | `{sha7}` + `staging-latest` (moved on each deploy) | `… /api:staging-latest` |
| Production promote | `{sha7}` + `prod-{semver}` | `… /api:prod-2026.4.21` |

Rules:

- **Never overwrite a `{sha7}` tag.** It is immutable by convention — if a sha is in production, its image must still exist.
- **Moving tags** (`staging-latest`, `prod-latest`) point at a sha tag. Pipelines re-tag, never re-push content.
- **Retention**: sha tags are kept for 90 days by the soft-delete policy. Pinned tags (`prod-*`) are kept forever — do not prune them.

## RBAC

All access is via Entra identities. Nobody has the ACR username/password.

| Principal | Role | Scope | Applied by |
|-----------|------|-------|-----------|
| `github-vorespant-dev` App Registration | AcrPush | `crvorespantshared` | `infra/environments/shared/main.bicep` |
| `github-vorespant-staging` App Registration | AcrPush | `crvorespantshared` | ditto |
| `github-vorespant-prod` App Registration | AcrPush | `crvorespantshared` | ditto |
| Each Container App user-assigned MI (per env) | AcrPull | `crvorespantshared` | Per-env `main.bicep` (COMP-005…008) |
| `Container Registry Data Reader` group | AcrPull | `crvorespantshared` | Portal, for humans inspecting images |

No `AcrDelete` role is assigned anywhere. Image deletion goes through the soft-delete recovery flow if needed.

## Networking

- Public network access is **Disabled**. The only way in is via private endpoint.
- Private DNS zone `privatelink.azurecr.io` is in `rg-vorespant-shared` and linked to:
  - `vnet-vorespant-dev-we`
  - `vnet-vorespant-staging-we`
  - `vnet-vorespant-prod-we`
- GitHub-hosted runners push via `az acr build` which connects through the `dedicated data endpoints` path over the public data plane — this works even with public control-plane disabled because `az acr build` tunnels through the ACR task agent inside Azure. If we ever move to self-hosted runners in a peered VNet, no config change needed.

## Common operations

### Push (CI only — don't do this locally)

```yaml
- uses: azure/login@v2
  with:
    client-id: ${{ vars.AZURE_CLIENT_ID_STAGING }}
    tenant-id: ${{ vars.AZURE_TENANT_ID }}
    subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID_STAGING }}

- run: |
    az acr build \
      --registry crvorespantshared \
      --image api:${GITHUB_SHA::7} \
      --file services/api/Vorespant.Api/Dockerfile \
      services/api
```

### Pull (from a Container App — no human action needed)

The app pulls via its user-assigned MI. If a revision won't start with "pull denied", the RBAC assignment is missing. Re-run the env's `main.bicep` deployment.

### Inspect an image locally

Requires `az login` + temporary public access exception via firewall rule. Default answer: **don't**. Use the portal's "Image Manifest" view instead.

### Recover a soft-deleted tag

```bash
az acr repository show-tags --name crvorespantshared --repository api --include-deleted
az acr repository untag --name crvorespantshared --image api@sha256:…   # cancel soft delete
```

### Promote staging → prod

Handled automatically by `deploy.yml` — the `deploy-prod` job re-tags the staging sha image as `prod-{semver}` and uses that tag in the `az containerapp update`. Manual promotion is only done via the rollback workflow.

## Content trust (Notary v1)

- Trust policy is **Enabled** on the registry.
- `az acr build` in CI signs images automatically using the pipeline MI (no local key).
- Container Apps do not enforce signature verification at pull time today — if DRS Security tightens the policy, this is where it'll happen.

## Troubleshooting

- **`UNAUTHORIZED: authentication required`** — the Container App's MI lost its AcrPull assignment. Re-run the env Bicep.
- **Pull works but is slow (> 10s per layer)** — you've hit the cold replication. First pull after geo-rep creation cross-region is always slow. Subsequent pulls are cached at the replica.
- **`az acr build` fails with `quota exceeded`** — we're on Premium so this usually means the ACR Task pool is busy. Retry once. If persistent, contact Microsoft support.
- **Private endpoint broken on a VNet** — check the DNS zone links list; a deleted and recreated VNet drops its link and must be re-added.

## Cost controls

- Premium is ~€40/month per replica + €0.10 per GB-month for storage. Two replicas + ~100 GB of images keeps us under €100.
- The monthly budget (`bgt-vorespant-acr-monthly`) alerts the platform owner via email + Teams webhook at 80% actual and 100% forecast.
- If we exceed €100 consistently, the first action is to prune the development tag cadence — dev branches push every commit, which inflates layer count.

## Related

- `infra/modules/acr.bicep` — the module
- `infra/environments/shared/main.bicep` — the deployment
- `docs/devops/workload-identity.md` — WIF setup
- `docs/devops/ci-cd.md` — where this sits in the pipeline
- `.github/workflows/deploy.yml` — build-push job
