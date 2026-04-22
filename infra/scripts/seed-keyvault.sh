#!/usr/bin/env bash
# =============================================================================
#  seed-keyvault.sh — seed Vores Pant secrets into a Key Vault (COMP-015/TASK-002)
# -----------------------------------------------------------------------------
#  Idempotently sets *placeholder* values for the baseline secrets every service
#  expects at cold start. Real values for FCM, ACS and DIS come from a secured
#  handoff with DRS ops and are written manually — this script is only safe
#  to run against dev and staging.
#
#  Safety gates:
#    * Refuses to run against kv-vorespant-prod-we unless --prod is passed AND
#      --confirm=<today-YYYYMMDD> matches the local date.
#    * Dry-run by default (prints what would change).
#    * Every secret is tagged with {Owner, Rotation, NextRotation}.
#
#  Usage (from repo root):
#    ./infra/scripts/seed-keyvault.sh --env dev
#    ./infra/scripts/seed-keyvault.sh --env staging --apply
#    ./infra/scripts/seed-keyvault.sh --env prod --apply --prod --confirm=20260421
# =============================================================================

set -euo pipefail
IFS=$'\n\t'

ENV=""
APPLY=0
PROD_FLAG=0
CONFIRM=""

usage() {
  sed -n '1,40p' "$0" | grep '^#'
  exit 1
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --env)        ENV="$2";        shift 2 ;;
    --apply)      APPLY=1;         shift ;;
    --prod)       PROD_FLAG=1;     shift ;;
    --confirm=*)  CONFIRM="${1#*=}"; shift ;;
    -h|--help)    usage ;;
    *)            echo "Unknown arg: $1" >&2; usage ;;
  esac
done

case "$ENV" in
  dev|staging|prod) ;;
  *) echo "--env must be one of: dev, staging, prod" >&2; exit 2 ;;
esac

VAULT="kv-vorespant-${ENV}-we"
TODAY=$(date -u +%Y-%m-%d)
NEXT_ROTATION=$(date -u -d '+90 days' +%Y-%m-%d 2>/dev/null || date -u -v+90d +%Y-%m-%d)

echo "▶  Target vault:     ${VAULT}"
echo "▶  Mode:             $([[ $APPLY -eq 1 ]] && echo APPLY || echo DRY-RUN)"
echo "▶  Today:            ${TODAY}"
echo "▶  Next rotation:    ${NEXT_ROTATION}"
echo

if [[ "$ENV" == "prod" ]]; then
  if [[ $PROD_FLAG -ne 1 ]]; then
    echo "✋  prod requires --prod" >&2; exit 3
  fi
  EXPECTED_CONFIRM=$(date -u +%Y%m%d)
  if [[ "$CONFIRM" != "$EXPECTED_CONFIRM" ]]; then
    echo "✋  prod requires --confirm=${EXPECTED_CONFIRM} (today's UTC date)" >&2; exit 4
  fi
fi

# ---------------------------------------------------------------------------
#  Secret catalogue
# ---------------------------------------------------------------------------
#  Format: <name>|<placeholder-or-generated>|<content-type>|<rotation-days>
#
#  - "generated-jwt-rsa-4096"  → generate RSA 4096 PEM here
#  - "generated-guid"          → generate GUID
#  - literal string            → used verbatim (placeholder)
#
#  Real values for ACS/FCM/DIS are manual handoffs: this script only ensures
#  the secret exists so services don't fail startup with KV-ref resolution.
# ---------------------------------------------------------------------------

SECRETS=(
  "Sql-ConnectionString|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|90"
  "Redis-Connection|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|90"
  "ServiceBus-Connection|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|90"
  "Jwt-SigningKey-Primary|generated-jwt-rsa-4096|application/x-pem-file|180"
  "Jwt-SigningKey-Secondary|generated-jwt-rsa-4096|application/x-pem-file|180"
  "Fcm-ServerKey-Primary|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|365"
  "Acs-Connection-Primary|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|180"
  "Dis-ClientSecret-Primary|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|90"
  "Sentry-Dsn|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|365"
  # ApplicationInsights-ConnectionString:
  #   Live source is the `monitoring` bicep module's `appInsightsConnectionString`
  #   output. `deploy.yml` reads that output after the env bicep deploys and runs
  #   `az keyvault secret set` to overwrite this placeholder. Keeping a placeholder
  #   here means cold deploys (or someone running this script by hand) won't leave
  #   services with a missing KV reference.
  "ApplicationInsights-ConnectionString|PLACEHOLDER-SET-VIA-BICEP-OUTPUT|text/plain|365"
  # Alert-routing secrets — referenced by infra/modules/alerts.bicep via KV ref
  # so the Bicep source tree stays free of Teams webhook URLs and PagerDuty keys.
  # Real values are onboarded during ops setup (see docs/observability/alert-catalog.md).
  "Teams-Webhook-Alerts|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|365"
  "PagerDuty-RoutingKey-Platform|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|365"
  "SwaDeploymentToken-Preview|PLACEHOLDER-SET-VIA-HANDOFF|text/plain|90"
)

gen_rsa_4096() {
  openssl genrsa 4096 2>/dev/null | base64 | tr -d '\n'
}

secret_exists() {
  local name="$1"
  az keyvault secret show --vault-name "$VAULT" --name "$name" >/dev/null 2>&1
}

set_secret() {
  local name="$1"
  local value="$2"
  local ctype="$3"
  local rotdays="$4"
  local rot_date
  rot_date=$(date -u -d "+${rotdays} days" +%Y-%m-%d 2>/dev/null || date -u -v+${rotdays}d +%Y-%m-%d)

  if secret_exists "$name"; then
    echo "•  ${name} — exists, skipping value write (tags only)"
    [[ $APPLY -eq 1 ]] && \
      az keyvault secret set-attributes \
        --vault-name "$VAULT" --name "$name" \
        --tags "Owner=platform@dansk-retursystem.dk" "Rotation=${rotdays}d" "NextRotation=${rot_date}" \
        >/dev/null
    return
  fi

  echo "+  ${name} — creating placeholder"
  if [[ $APPLY -eq 1 ]]; then
    az keyvault secret set \
      --vault-name "$VAULT" \
      --name "$name" \
      --value "$value" \
      --content-type "$ctype" \
      --tags "Owner=platform@dansk-retursystem.dk" "Rotation=${rotdays}d" "NextRotation=${rot_date}" \
      >/dev/null
  fi
}

for row in "${SECRETS[@]}"; do
  IFS='|' read -r name value ctype rotdays <<<"$row"
  if [[ "$value" == "generated-jwt-rsa-4096" ]]; then
    value=$(gen_rsa_4096)
  fi
  set_secret "$name" "$value" "$ctype" "$rotdays"
done

echo
echo "✓  Done. Run 'az keyvault secret list --vault-name ${VAULT} -o table' to verify."
echo "  Record any manual handoff values in docs/security/secrets-inventory.md."
