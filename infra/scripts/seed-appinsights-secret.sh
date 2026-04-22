#!/usr/bin/env bash
# =============================================================================
#  seed-appinsights-secret.sh — copy App Insights connection string into KV
# -----------------------------------------------------------------------------
#  The monitoring Bicep module emits `appInsightsConnectionString` as a secure
#  output. Services reference `ApplicationInsights-ConnectionString` by KV
#  reference. This script bridges the two — read the deployment output, write
#  the secret.
#
#  Runs after `az deployment sub create …` for the target env. Idempotent:
#  overwrites the existing secret (KV soft-delete keeps old versions for 90 d).
#
#  Usage:
#    ./infra/scripts/seed-appinsights-secret.sh --env dev
#    ./infra/scripts/seed-appinsights-secret.sh --env staging
#    ./infra/scripts/seed-appinsights-secret.sh --env prod --deployment-name vorespant-prod-abc123
# =============================================================================

set -euo pipefail
IFS=$'\n\t'

ENV=""
DEPLOYMENT_NAME=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env)               ENV="$2";             shift 2 ;;
    --deployment-name)   DEPLOYMENT_NAME="$2"; shift 2 ;;
    -h|--help)
      sed -n '1,25p' "$0" | grep '^#'
      exit 1
      ;;
    *) echo "Unknown arg: $1" >&2; exit 2 ;;
  esac
done

case "$ENV" in
  dev|staging|prod) ;;
  *) echo "--env must be one of: dev, staging, prod" >&2; exit 2 ;;
esac

VAULT="kv-vorespant-${ENV}-we"

# Find the most recent subscription-scope deployment that targeted this env if
# the caller didn't pin one. Bicep deployments in this repo are named
# vorespant-${env}-${sha}.
if [[ -z "$DEPLOYMENT_NAME" ]]; then
  DEPLOYMENT_NAME=$(az deployment sub list \
    --query "[?starts_with(name, 'vorespant-${ENV}-') && properties.provisioningState=='Succeeded'] | sort_by(@, &properties.timestamp) | [-1].name" \
    -o tsv)
  if [[ -z "$DEPLOYMENT_NAME" ]]; then
    echo "✋  No succeeded deployments named vorespant-${ENV}-* found" >&2; exit 3
  fi
  echo "▶  Latest deployment: ${DEPLOYMENT_NAME}"
fi

CONN=$(az deployment sub show \
  --name "$DEPLOYMENT_NAME" \
  --query "properties.outputs.appInsightsConnectionString.value" \
  -o tsv)

if [[ -z "$CONN" || "$CONN" == "null" ]]; then
  echo "✋  Deployment ${DEPLOYMENT_NAME} has no appInsightsConnectionString output" >&2
  exit 4
fi

NEXT_ROTATION=$(date -u -d '+365 days' +%Y-%m-%d 2>/dev/null || date -u -v+365d +%Y-%m-%d)

echo "▶  Writing ApplicationInsights-ConnectionString → ${VAULT}"

az keyvault secret set \
  --vault-name "$VAULT" \
  --name "ApplicationInsights-ConnectionString" \
  --value "$CONN" \
  --content-type "text/plain" \
  --tags "Owner=platform@dansk-retursystem.dk" "Rotation=365d" "NextRotation=${NEXT_ROTATION}" "Source=bicep-output" \
  >/dev/null

echo "✓  Done. Services will pick this up on next revision restart."
