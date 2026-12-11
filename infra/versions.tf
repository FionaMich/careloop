terraform {
  required_version = ">= 1.9.0"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.81"
    }
  }
}

provider "azurerm" {
  features {
    # Shared keys are off on every storage account, so the provider must not poll the data plane with a key
    # after creating one (the imaging account failed exactly there); containers are managed through the resource manager API.
    storage {
      data_plane_available = false
    }
    key_vault {
      # A dev environment is destroyed and rebuilt often; keep the vault name reusable.
      purge_soft_delete_on_destroy    = true
      recover_soft_deleted_key_vaults = true
    }
    resource_group {
      prevent_deletion_if_contains_resources = false
    }
  }

  subscription_id = var.subscription_id
  tenant_id       = var.tenant_id

  # The CI identity only has rights on one resource group, so it cannot register
  # resource providers. scripts/bootstrap-state.sh registers them once instead.
  resource_provider_registrations = "none"
}
