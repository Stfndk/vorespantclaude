# Deployment (COMP-002 / TASK-008)

The Vores Pant web portal ships as an Azure Static Web Apps (SWA) site and is
served to the public via Azure Front Door (AFD). This doc is the runbook for
release + rollback.

## Topology

```
Browser ──▶ AFD (app.vorespant.dk)
            │   cache: true   compression: on   WAF: Prevention (prod)
            ▼
           SWA (swa-vorespant-{env}-we)
            │   production slot:  current release
            │   preview  slots:   one per open PR (pr-preview.yml)
            ▼
           Static assets (.next output) + /api/proxy/** routes into Next.js
                                           (which talk to api.vorespant.dk)
```

Each environment (`dev`, `staging`, `prod`) gets its own SWA resource. AFD
links to the SWA's `defaultHostname`, so rotating the SWA — or flipping to a
new one — just means updating the `webHostname` param in `frontdoor.bicep`.

## Infrastructure

- Module: `infra/modules/static-web-app.bicep`
- Per-env wrapper: `infra/environments/{dev,staging,prod}/web.bicep`
- Wired into `main.bicep` before the Front Door module so AFD can consume
  the SWA's `defaultHostname`.

Key choices that the module enforces:

1. **Standard tier.** Required for `app_settings`, preview slots, and the
   custom-domain-via-AFD story.
2. **`skipGithubActionWorkflowGeneration: true`.** We author `deploy.yml`
   and `pr-preview.yml` ourselves. Letting SWA inject its own workflow file
   would clobber them.
3. **Built-in auth disabled.** The portal runs MSAL on the client
   (COMP-002/TASK-002); any redirect through SWA's `/.auth/*` facade would
   short-circuit the client-side flow.
4. **`stagingEnvironmentPolicy: Enabled`.** Preview slots (`pr-<N>`) are
   populated by `pr-preview.yml`; the production slot is always the
   `main`-branch release.

## Environment variables

The module surfaces these through `app_settings` (`Microsoft.Web/staticSites/config`
named `appsettings`). Every key here is readable by the running Next.js
process as `process.env.*`:

| Var | Example (prod) | Notes |
|-----|----------------|-------|
| `NEXT_PUBLIC_API_BASE` | `https://api.vorespant.dk` | Browser-visible. Must always be the AFD-terminated hostname, never the raw APIM FQDN. |
| `NEXT_PUBLIC_MSAL_CLIENT_ID` | `00000000-…` | Per-env Workforce-tenant App Registration from COMP-013-014/TASK-002. |
| `NEXT_PUBLIC_ENVIRONMENT` | `production` | Drives the env badge in the TopBar. `production` hides the badge entirely. |
| `SENTRY_DSN` | `https://…@o123.ingest.sentry.io/p` | DSN (not a secret key). Per-env Sentry project. |
| `SENTRY_ENVIRONMENT` | `production` | Set on every Sentry event. |

The values come from `infra/environments/{env}/web.bicep` parameters, which
the pipeline passes in from GitHub Actions `vars:` at deploy time. None of
these are server secrets — `NEXT_PUBLIC_*` is safe on the client bundle by
definition, and `SENTRY_DSN` is a DSN not a key.

## GitHub Actions pipeline

The portal piggybacks on the main `deploy.yml`:

1. **`deploy-web-staging`** runs after the API Container Apps have finished
   rolling in staging. It `npm ci`'s under `apps/web`, fetches the staging
   SWA deployment token from Key Vault (`kv-vorespant-staging-we` →
   `Swa-DeploymentToken-Staging`), and calls
   [`Azure/static-web-apps-deploy@v1`](https://github.com/Azure/static-web-apps-deploy)
   with `action: upload` into the production slot.
2. **`smoke-staging`** now depends on both the ACA roll and the web roll
   being green, so a web-only regression blocks the promotion gate.
3. **`deploy-web-prod`** mirrors the staging job but reads
   `Swa-DeploymentToken-Prod` from the prod Key Vault, and runs behind the
   `production` GitHub environment gate.
4. **`notify`** now lists web results in the Teams / PagerDuty notification.

PR previews come from `.github/workflows/pr-preview.yml`, which targets
`pr-<number>` slots. Those use a separate KV secret
(`SwaDeploymentToken-Preview`) so rotating preview tokens doesn't invalidate
the production pipeline.

## Secret seeding

Before the first deploy:

```bash
# Staging
az keyvault secret set --vault-name kv-vorespant-staging-we \
  --name Swa-DeploymentToken-Staging \
  --value "$(az staticwebapp secrets list \
    --name swa-vorespant-staging-we \
    --resource-group rg-vorespant-staging \
    --query properties.apiKey -o tsv)"

# Prod
az keyvault secret set --vault-name kv-vorespant-prod-we \
  --name Swa-DeploymentToken-Prod \
  --value "$(az staticwebapp secrets list \
    --name swa-vorespant-prod-we \
    --resource-group rg-vorespant-prod \
    --query properties.apiKey -o tsv)"
```

Rotate these on a 90-day cadence — the `az staticwebapp secrets reset-api-key`
command invalidates the old token immediately, so run it only while the
pipeline is idle.

## Rollback

Two dimensions to roll back:

1. **Code rollback (fast path).** Run the `Rollback` workflow with a prior
   commit SHA. The web portal doesn't use container images — the rollback
   runs the same `Azure/static-web-apps-deploy@v1` action against the older
   `apps/web` tree, landing in <3 min.
2. **SWA outage (AFD-level rollback).** If SWA itself is misbehaving in one
   region, Front Door's origin group has only one origin per env today, so
   the cleanest recovery is to update the Bicep `webHostname` param to the
   previous SWA's defaultHostname and re-run the `frontdoor` module. Target
   time-to-rollback: 5 min.

Both paths are covered by the broader deployment runbook at
`architecture/operations/runbooks/rollback-deployment.md`.

## Custom domain

`app.vorespant.dk` is bound at the AFD layer, not at SWA. Bicep module
`frontdoor.bicep` creates the `app-vorespant-dk` custom domain resource and
the Managed Certificate when `bindCustomDomain == true` (prod only). The SWA
itself stays on its Azure-assigned `*.azurestaticapps.net` hostname — AFD's
`webOrigin` points at that hostname and sets `originHostHeader`
appropriately, so the SWA never needs to know it's behind a custom domain.

Why not bind the custom domain directly to SWA? Three reasons:

1. WAF — the OWASP + Bot Manager stack lives on AFD, not SWA.
2. Unified TLS posture — one Managed Certificate termination point across
   the portal + API.
3. Consistent rollback story — the same "swap the origin" lever applies to
   every edge-facing component.

## Gotchas

- **Do not enable SWA built-in auth.** If you see `/.auth/login/aad`
  redirects in the browser, the `AUTH_ENABLED` setting has drifted — check
  `Microsoft.Web/staticSites/config@functionappsettings`. MSAL owns the
  sign-in UX.
- **Preview slots share the `pr-preview.yml` token, not the prod one.**
  Mixing them up tears down production.
- **`output_location` must be `.next`**, not `out/`. The portal runs in
  Next.js standalone mode; a static export would break the `/api/proxy/**`
  edge routes.
- **The SWA `appSettings` block is whole-document replace.** Any key not in
  `web.bicep`'s `appSettings` object is deleted on the next deploy. Add
  new vars to the Bicep wrapper, not to the Portal.
