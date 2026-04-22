# Workload Identity Federation — GitHub Actions → Azure

All CI/CD authentication to Azure is done via **Workload Identity Federation (WIF)**.
No service-principal secrets are ever stored in GitHub. Instead, GitHub's OIDC
token is exchanged for an Azure AD token at run time, scoped to a specific repo
+ branch (or PR).

This follows the `infrastructure.md` standard and is non-negotiable.

## Three App Registrations — one per environment

| Environment | App Registration | Subscription | Resource Group | Subject claim |
|-------------|-----------------|--------------|----------------|--------------|
| dev | `github-vorespant-dev` | `vorespant-dev` | `rg-vorespant-dev` | `repo:drs-dk/vorespant:pull_request` |
| staging | `github-vorespant-staging` | `vorespant-staging` | `rg-vorespant-staging` | `repo:drs-dk/vorespant:ref:refs/heads/main` |
| prod | `github-vorespant-prod` | `vorespant-prod` | `rg-vorespant-prod` | `repo:drs-dk/vorespant:environment:production` |

The prod subject uses `environment:production` so the federation only fires
when the GitHub `production` Environment approval gate has been crossed — a
compromised fork PR cannot push to prod.

## Provisioning script

```bash
#!/usr/bin/env bash
set -euo pipefail

TENANT_ID="<drs-tenant-id>"
REPO="drs-dk/vorespant"

provision_env() {
  local ENV_NAME="$1"
  local SUB_ID="$2"
  local SUBJECT="$3"
  local APP_NAME="github-vorespant-${ENV_NAME}"
  local RG="rg-vorespant-${ENV_NAME}"

  echo "=== ${APP_NAME} ==="

  # 1. App registration + service principal
  APP_ID=$(az ad app create --display-name "${APP_NAME}" --query appId -o tsv)
  az ad sp create --id "${APP_ID}"
  OBJ_ID=$(az ad app show --id "${APP_ID}" --query id -o tsv)

  # 2. Federated credential — EXACT subject string matters
  az ad app federated-credential create --id "${OBJ_ID}" --parameters "{
    \"name\": \"github-${ENV_NAME}\",
    \"issuer\": \"https://token.actions.githubusercontent.com\",
    \"subject\": \"${SUBJECT}\",
    \"audiences\": [\"api://AzureADTokenExchange\"]
  }"

  # 3. RBAC on the env resource group
  az role assignment create \
    --assignee "${APP_ID}" \
    --role "Contributor" \
    --scope "/subscriptions/${SUB_ID}/resourceGroups/${RG}"

  # 4. Prod needs 'User Access Administrator' to manage MI role assignments in Bicep
  if [[ "${ENV_NAME}" == "prod" ]]; then
    az role assignment create \
      --assignee "${APP_ID}" \
      --role "User Access Administrator" \
      --scope "/subscriptions/${SUB_ID}/resourceGroups/${RG}" \
      --condition "@Resource[Microsoft.Authorization/roleAssignments:PrincipalType] StringEquals 'ServicePrincipal'" \
      --condition-version "2.0"
  fi

  # 5. AcrPull on the shared ACR (no Contributor needed for just deploy)
  ACR_ID=$(az acr show --name crvorespantshared --query id -o tsv)
  az role assignment create --assignee "${APP_ID}" --role "AcrPush" --scope "${ACR_ID}"

  echo "${APP_NAME} client-id: ${APP_ID}"
}

provision_env dev     "<dev-sub-id>"     "repo:${REPO}:pull_request"
provision_env staging "<staging-sub-id>" "repo:${REPO}:ref:refs/heads/main"
provision_env prod    "<prod-sub-id>"    "repo:${REPO}:environment:production"
```

Save the three `client-id` values — you enter them as GitHub Variables next.

## GitHub — repository Variables

**Variables, not Secrets**: none of these values are credentials on their own.
Set them at the repository level so every environment's workflow can read them:

```bash
gh variable set AZURE_TENANT_ID            --body "<drs-tenant-id>"
gh variable set AZURE_CLIENT_ID_DEV        --body "<dev-app-id>"
gh variable set AZURE_CLIENT_ID_STAGING    --body "<staging-app-id>"
gh variable set AZURE_CLIENT_ID_PROD       --body "<prod-app-id>"
gh variable set AZURE_SUBSCRIPTION_ID_DEV  --body "<dev-sub-id>"
gh variable set AZURE_SUBSCRIPTION_ID_STAGING --body "<staging-sub-id>"
gh variable set AZURE_SUBSCRIPTION_ID_PROD --body "<prod-sub-id>"
```

Each GitHub Environment can also override these via its own environment-scoped
variables — the workflow selects the right pair based on `environment: staging`
vs `environment: production`.

## Using WIF in a workflow

```yaml
permissions:
  id-token: write  # REQUIRED for OIDC
  contents: read

jobs:
  deploy:
    runs-on: ubuntu-latest
    environment: staging
    steps:
      - uses: azure/login@v2
        with:
          client-id: ${{ vars.AZURE_CLIENT_ID_STAGING }}
          tenant-id: ${{ vars.AZURE_TENANT_ID }}
          subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID_STAGING }}
      - run: az account show
```

## Verification

1. Merge a PR containing `.github/workflows/hello.yml` (the smoke workflow).
2. Trigger it manually: `gh workflow run hello.yml -f env=staging`.
3. The `az account show` step must print the correct subscription. A generic
   `AADSTS70021` means the subject claim is wrong — check the trailing slash,
   branch name, or that you're running from a PR vs push as expected.

## Adding a new environment

1. Pick a name (e.g. `uat`), subscription, and resource group.
2. Run the provisioning script block with the new triple.
3. Add `AZURE_CLIENT_ID_UAT` + `AZURE_SUBSCRIPTION_ID_UAT` as repo variables.
4. Create the GitHub Environment in the repo UI and configure reviewers.
5. Extend `deploy.yml` with a new job gated on `environment: uat`.

## Gotchas

- The subject string is an **exact** match, including case. `Refs` vs `refs` will silently fail the exchange.
- Audiences are fixed: always `api://AzureADTokenExchange`.
- WIF works for `workflow_run` and `workflow_dispatch` too — just keep the subject pattern consistent.
- The DRS workforce tenant is used. External Identities (CIAM) is a **separate** tenant and must not be confused with the workforce tenant when configuring WIF.
