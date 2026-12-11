#!/usr/bin/env bash
# FOR FIONA TO RUN BY HAND, once, from her own terminal after `az login`.
# Only a person runs this script, never CI: it creates Azure resources.
#
# Creates the Terraform state storage account and container, registers the resource providers
# the CI identity is not allowed to register, and prints the values the workflows need.
# Safe to re-run: every step checks before it creates.
set -euo pipefail

SUBSCRIPTION_ID="${SUBSCRIPTION_ID:-$(az account show --query id -o tsv)}"
LOCATION="${LOCATION:-centralus}"
LOCATION_SHORT="${LOCATION_SHORT:-cus}" # must match the naming map in infra/main.tf
STATE_RG="rg-careloop-tfstate-${LOCATION_SHORT}"
SUFFIX="$(printf '%s' "$SUBSCRIPTION_ID" | sha1sum | cut -c1-4)"
STATE_SA="stcareloopstate${SUFFIX}"
STATE_CONTAINER="tfstate"
TAGS="product=careloop environment=shared owner=fiona cost-centre=careloop-portfolio"

az account set --subscription "$SUBSCRIPTION_ID"

echo "Registering resource providers (one-off, needs subscription rights)..."
for ns in Microsoft.ContainerService Microsoft.DBforPostgreSQL Microsoft.ServiceBus \
  Microsoft.ContainerRegistry Microsoft.KeyVault Microsoft.OperationalInsights Microsoft.Insights \
  Microsoft.Consumption Microsoft.PolicyInsights Microsoft.ManagedIdentity Microsoft.Network \
  Microsoft.Storage Microsoft.Authorization Microsoft.Compute Microsoft.MachineLearningServices; do
  az provider register --namespace "$ns" --wait >/dev/null
done

echo "Creating state resource group and storage account..."
# shellcheck disable=SC2086 # TAGS is a deliberate word list
az group create --name "$STATE_RG" --location "$LOCATION" --tags $TAGS >/dev/null
if ! az storage account show --name "$STATE_SA" --resource-group "$STATE_RG" >/dev/null 2>&1; then
  # shellcheck disable=SC2086
  az storage account create --name "$STATE_SA" --resource-group "$STATE_RG" --location "$LOCATION" \
    --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 \
    --allow-blob-public-access false --allow-shared-key-access false --tags $TAGS >/dev/null
fi
az storage account blob-service-properties update --account-name "$STATE_SA" --resource-group "$STATE_RG" \
  --enable-versioning true --enable-delete-retention true --delete-retention-days 14 >/dev/null

# Shared keys are off, so even the owner needs a data role to create the container.
ME="$(az ad signed-in-user show --query id -o tsv)"
SA_ID="$(az storage account show --name "$STATE_SA" --resource-group "$STATE_RG" --query id -o tsv)"
az role assignment create --assignee-object-id "$ME" --assignee-principal-type User \
  --role "Storage Blob Data Contributor" --scope "$SA_ID" >/dev/null 2>&1 || true

for attempt in 1 2 3 4 5 6; do
  if az storage container create --name "$STATE_CONTAINER" --account-name "$STATE_SA" --auth-mode login >/dev/null 2>&1; then
    break
  fi
  echo "Waiting for the role assignment to propagate (attempt $attempt)..."
  sleep 20
done

cat <<EOF

State backend ready. Run these once in the careloop repository to give the workflows the values:

  gh variable set TFSTATE_RESOURCE_GROUP  --body "$STATE_RG"
  gh variable set TFSTATE_STORAGE_ACCOUNT --body "$STATE_SA"
  gh variable set TFSTATE_CONTAINER       --body "$STATE_CONTAINER"

Local use:

  cd infra && terraform init \\
    -backend-config="resource_group_name=$STATE_RG" \\
    -backend-config="storage_account_name=$STATE_SA" \\
    -backend-config="container_name=$STATE_CONTAINER" \\
    -backend-config="key=careloop/dev.tfstate"

Next: infra/scripts/github-oidc.sh
EOF
