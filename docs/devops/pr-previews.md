# PR previews (web portal)

Every pull request that touches `apps/web` spawns an isolated preview URL on
Azure Static Web Apps. Product, design, and reviewers can poke at the change
before it's merged.

## How it works

1. The `pr-preview.yml` workflow triggers on PR `opened`, `synchronize`, `reopened`.
2. It logs in to Azure via WIF, pulls the SWA deployment token from Key Vault
   (`kv-vorespant-staging-we` → `SwaDeploymentToken-Preview`), then runs
   `Azure/static-web-apps-deploy@v1` with `deployment_environment: pr-<n>`.
3. It posts (or updates) a sticky comment on the PR with the preview URL.
4. On PR `closed` (merged or not), it runs the same action with `action: close`
   to delete the preview.

## URL shape

```
https://pr-<PR_NUMBER>.stapp-vorespant-staging.westeurope.azurestaticapps.net
```

The preview talks to the **staging API** (`https://api.vorespant-staging.dk`).
If your PR also changes backend behaviour, deploy that PR to staging first and
wait for the `deploy-staging` workflow to finish before testing the preview.

## Allowed origins

The staging API's CORS and CSP configurations allow the preview subdomain
pattern `https://pr-*.stapp-vorespant-staging.westeurope.azurestaticapps.net`.
If you open a preview and see CORS errors:

1. Check `infra/modules/container-app.bicep` — the `AllowedWebOrigins` env var must include the preview glob.
2. Look at the response for `Content-Security-Policy` and confirm `connect-src` allows the staging API.

## Feature-flag caveats

Previews inherit the **staging** feature-flag state. If your PR flips a flag for
reviewers to see, set it in staging App Config (`Config__FeatureFlag__<name>`)
before asking for review — previews do not have their own config store.

## Cleaning up orphans

If a workflow run fails and leaves a preview environment behind, tear it down
manually:

```bash
az staticwebapp environment delete \
  --name stapp-vorespant-staging \
  --resource-group rg-vorespant-staging \
  --environment-name pr-<N>
```

## Cost

SWA preview environments are free on the Standard plan up to 10 concurrent
previews. Above that, each extra preview is pro-rated. We expect to stay well
under the limit in normal development.
