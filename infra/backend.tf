# Remote state in Azure Blob Storage. Nothing is hard-coded: pass the values with
#   terraform init -backend-config="resource_group_name=..." \
#                  -backend-config="storage_account_name=..." \
#                  -backend-config="container_name=tfstate" \
#                  -backend-config="key=careloop/dev.tfstate"
# Authentication uses Entra ID (the OIDC identity in CI, `az login` locally), never a storage key.
terraform {
  backend "azurerm" {
    use_azuread_auth = true
  }
}
