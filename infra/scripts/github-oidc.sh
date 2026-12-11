#!/usr/bin/env bash
# FOR FIONA TO RUN BY HAND, once, after bootstrap-state.sh, from her own terminal after `az login`.
# Only a person runs this script, never CI: it creates identities and role assignments.
#
# Sets up OIDC federation between GitHub Actions and Azure, so no cloud key is ever stored:
#   careloop-gh-plan    trusted by pull requests;  read-only (Reader, state Blob Data Reader)
#   careloop-gh-deploy  trusted only by the `production` GitHub environment, which needs Fiona's
#                       approval; Contributor, User Access Administrator and Resource Policy
#                       Contributor on the resource group, Blob Data Contributor on the state account
# Two identities, not one, because role assignments belong to the identity: a pull request must
# never be able to apply. It also creates the resource group, since the identities need it to
# exist before Terraform can run (Terraform adopts it with an import block).
# Safe to re-run: every step checks before it creates.
set -euo pipefail

REPO="${REPO:-FionaMich/careloop}"
ENVIRONMENT="${ENVIRONMENT:-dev}"
LOCATION="${LOCATION:-centralus}"
LOCATION_SHORT="${LOCATION_SHORT:-cus}" # must match the naming map in infra/main.tf
SUBSCRIPTION_ID="${SUBSCRIPTION_ID:-$(az account show --query id -o tsv)}"
TENANT_ID="$(az account show --query tenantId -o tsv)"
SUFFIX="$(printf '%s' "$SUBSCRIPTION_ID" | sha1sum | cut -c1-4)"
RG="rg-careloop-${ENVIRONMENT}-${LOCATION_SHORT}"
STATE_RG="rg-careloop-tfstate-${LOCATION_SHORT}"
STATE_SA="stcareloopstate${SUFFIX}"
TAGS="product=careloop environment=${ENVIRONMENT} owner=fiona cost-centre=careloop-portfolio"

az account set --subscription "$SUBSCRIPTION_ID"

# shellcheck disable=SC2086 # TAGS is a deliberate word list
az group create --name "$RG" --location "$LOCATION" --tags $TAGS >/dev/null
RG_ID="$(az group show --name "$RG" --query id -o tsv)"
SA_ID="$(az storage account show --name "$STATE_SA" --resource-group "$STATE_RG" --query id -o tsv)"

# Prints the client id of an app registration, creating the app and its service principal if needed.
ensure_app() {
  local name="$1" app_id
  app_id="$(az ad app list --display-name "$name" --query '[0].appId' -o tsv)"
  if [ -z "$app_id" ]; then
    app_id="$(az ad app create --display-name "$name" --query appId -o tsv)"
  fi
  az ad sp show --id "$app_id" >/dev/null 2>&1 || az ad sp create --id "$app_id" >/dev/null
  printf '%s' "$app_id"
}

ensure_federated_credential() {
  local app_id="$1" cred_name="$2" subject="$3"
  if [ -z "$(az ad app federated-credential list --id "$app_id" --query "[?name=='${cred_name}'].name" -o tsv)" ]; then
    az ad app federated-credential create --id "$app_id" --parameters "{
      \"name\": \"${cred_name}\",
      \"issuer\": \"https://token.actions.githubusercontent.com\",
      \"subject\": \"${subject}\",
      \"audiences\": [\"api://AzureADTokenExchange\"]
    }" >/dev/null
  fi
}

assign() {
  local app_id="$1" role="$2" scope="$3"
  az role assignment create --assignee "$app_id" --role "$role" --scope "$scope" >/dev/null 2>&1 || true
}

PLAN_ID="$(ensure_app careloop-gh-plan)"
DEPLOY_ID="$(ensure_app careloop-gh-deploy)"

# GitHub now presents subjects with the owner and repository ids embedded (repo:owner@id/name@id:...),
# so both forms are registered; the id form survives a rename, the plain form keeps older runners working.
OWNER_ID="$(gh api "users/${REPO%%/*}" -q .id)"
REPO_ID="$(gh api "repos/${REPO}" -q .id)"
REPO_WITH_IDS="${REPO%%/*}@${OWNER_ID}/${REPO##*/}@${REPO_ID}"
ensure_federated_credential "$PLAN_ID" "pull-request" "repo:${REPO}:pull_request"
ensure_federated_credential "$PLAN_ID" "pull-request-ids" "repo:${REPO_WITH_IDS}:pull_request"
ensure_federated_credential "$DEPLOY_ID" "environment-production" "repo:${REPO}:environment:production"
ensure_federated_credential "$DEPLOY_ID" "environment-production-ids" "repo:${REPO_WITH_IDS}:environment:production"

assign "$PLAN_ID" "Reader" "$RG_ID"
# Reading the AKS resource during refresh calls listClusterUserCredential, which Reader does not include.
assign "$PLAN_ID" "Azure Kubernetes Service Cluster User Role" "$RG_ID"
assign "$PLAN_ID" "Storage Blob Data Reader" "$SA_ID"

assign "$DEPLOY_ID" "Contributor" "$RG_ID"
assign "$DEPLOY_ID" "User Access Administrator" "$RG_ID"
assign "$DEPLOY_ID" "Resource Policy Contributor" "$RG_ID"
assign "$DEPLOY_ID" "Storage Blob Data Contributor" "$SA_ID"

ME_ID="$(az ad signed-in-user show --query id -o tsv)"
ME_NAME="$(az ad signed-in-user show --query userPrincipalName -o tsv)"

cat <<EOF

OIDC identities ready. Run these in the careloop repository (they are identifiers, not secrets):

  gh variable set AZURE_TENANT_ID       --body "$TENANT_ID"
  gh variable set AZURE_SUBSCRIPTION_ID --body "$SUBSCRIPTION_ID"
  gh variable set AZURE_CLIENT_ID_PLAN   --body "$PLAN_ID"
  gh variable set AZURE_CLIENT_ID_DEPLOY --body "$DEPLOY_ID"

Your own details, passed to Terraform as variables (kept out of the public repository):

  gh variable set ADMIN_OBJECT_ID      --body "$ME_ID"
  gh variable set ADMIN_PRINCIPAL_NAME --body "$ME_NAME"
  gh variable set BUDGET_EMAIL         --body "<the address that should receive budget alerts>"

Still to do in GitHub (Settings, Environments): create an environment named "production" with
yourself as a required reviewer. Only that environment can obtain the deploy identity.
EOF
