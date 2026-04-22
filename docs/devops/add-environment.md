# Runbook — Add a new environment

**Target:** Provision a new Azure environment (e.g. `uat`, `demo`) wired through Workload Identity Federation and the existing CI/CD pipelines.

**Time to completion:** ~2 hours of platform-lead time.

## 1. Pick the name

- Short, lowercase, matches the Azure resource naming standard: `{product}-{env}-{region}-...`
- Reserved: `dev`, `staging`, `production`. Anything else is fair game.

Record the choice in this doc before proceeding, so a future reader knows the full set.

## 2. Azure — subscription & RG

```bash
SUB="<new-subscription-id>"
ENV="<new-env-name>"

az account set --subscription "$SUB"
az group create --name "rg-vorespant-$ENV" --location westeurope --tags product=vorespant env="$ENV"
```

## 3. Azure AD App Registration (WIF)

Use the pattern from `docs/devops/workload-identity.md`:

```bash
APP_NAME="github-vorespant-$ENV"
SUBJECT="repo:drs-dk/vorespant:environment:$ENV"   # or :ref:refs/heads/main

APP_ID=$(az ad app create --display-name "$APP_NAME" --query appId -o tsv)
OBJ_ID=$(az ad app show --id "$APP_ID" --query id -o tsv)
az ad sp create --id "$APP_ID"

az ad app federated-credential create --id "$OBJ_ID" --parameters "{
  \"name\": \"github-$ENV\",
  \"issuer\": \"https://token.actions.githubusercontent.com\",
  \"subject\": \"$SUBJECT\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"

az role assignment create --assignee "$APP_ID" --role Contributor \
  --scope "/subscriptions/$SUB/resourceGroups/rg-vorespant-$ENV"

az role assignment create --assignee "$APP_ID" --role AcrPush \
  --scope "$(az acr show --name crvorespantshared --query id -o tsv)"
```

## 4. GitHub — variables + Environment

```bash
gh variable set AZURE_CLIENT_ID_${ENV^^} --body "$APP_ID"
gh variable set AZURE_SUBSCRIPTION_ID_${ENV^^} --body "$SUB"
```

Create the GitHub Environment via the UI:

1. Repo → Settings → Environments → New environment → `$ENV`
2. Add environment-scoped variables: `AZURE_CLIENT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_TENANT_ID`
3. Add reviewers if this is a gated environment (prod-like)
4. Set deployment branch rules — restrict to `main` for anything higher than `dev`

## 5. Infra — Bicep wrapper

```bash
mkdir -p infra/environments/$ENV
cp infra/environments/staging/api.bicep infra/environments/$ENV/api.bicep
# Edit: env name, sku, replica counts, naming suffix
```

Create the `main.bicep` for the env that composes all modules (API, Key Vault, SQL, Redis, Service Bus, ACR reference, monitoring).

## 6. Pipeline — extend `deploy.yml`

Copy the staging job block and point it at the new env. Make sure it:

- has `environment: $ENV`
- has its own what-if → migrate → deploy → smoke chain
- is gated (or not) per business policy

## 7. Smoke test WIF

```bash
gh workflow run hello.yml -f env=$ENV
```

Green ✅ → you're done. Red ❌ → the subject claim is wrong; see the gotchas in `workload-identity.md`.

## 8. Update the docs

- `docs/devops/workload-identity.md` — add row to the "Three App Registrations" table
- `docs/devops/ci-cd.md` — add the environment to the flow diagram
- This page — record the new env in the "Reserved" list at the top

Done. Welcome the new environment to the party.
