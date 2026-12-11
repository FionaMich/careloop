# Imaging Lab (CareLoop v2): a small Blob container for synthetic study images and an Azure Machine
# Learning workspace used only as the model registry (no compute, no endpoints; training runs on
# free Kaggle or Colab GPUs and MLflow logs to this workspace). Approved by Fiona on 2026-12-11.

variable "name" {
  description = "Base name, letters and digits only for the storage account."
  type        = string
}
variable "location" { type = string }
variable "resource_group_name" { type = string }
variable "key_vault_id" { type = string }
variable "application_insights_id" { type = string }
variable "container_registry_id" { type = string }
variable "tags" { type = map(string) }

variable "uploader_principal_id" {
  description = "Object id of the human who uploads trained model files to the models container (the administrator). Blob Data Contributor on that container only."
  type        = string
}

variable "reader_principal_ids" {
  description = "Workload identities that read and write study images (the imaging service)."
  type        = map(string)
  default     = {}
}

# One account with two containers: studies (synthetic DICOM and PNG, lifecycle-deleted after 30
# days) and the workspace's own default store. Shared keys are off: every reader uses Entra ID.
resource "azurerm_storage_account" "this" {
  name                            = "st${var.name}"
  location                        = var.location
  resource_group_name             = var.resource_group_name
  account_tier                    = "Standard"
  account_replication_type        = "LRS"
  account_kind                    = "StorageV2"
  min_tls_version                 = "TLS1_2"
  https_traffic_only_enabled      = true
  shared_access_key_enabled       = false
  allow_nested_items_to_be_public = false
  default_to_oauth_authentication = true
  tags                            = var.tags

  blob_properties {
    versioning_enabled = false
    delete_retention_policy { days = 7 }
  }
}

resource "azurerm_storage_container" "studies" {
  name                  = "studies"
  storage_account_id    = azurerm_storage_account.this.id
  container_access_type = "private"
}

resource "azurerm_storage_management_policy" "studies" {
  storage_account_id = azurerm_storage_account.this.id
  rule {
    name    = "studies-30-days"
    enabled = true
    filters {
      prefix_match = ["studies/"]
      blob_types   = ["blockBlob"]
    }
    actions {
      base_blob { delete_after_days_since_modification_greater_than = 30 }
    }
  }
}

# Trained model files (ONNX, sidecars, PatchCore bank) the imaging pods pull at startup; versioned, never deleted by lifecycle.
resource "azurerm_storage_container" "models" {
  name                  = "models"
  storage_account_id    = azurerm_storage_account.this.id
  container_access_type = "private"
}

resource "azurerm_role_assignment" "models_reader" {
  for_each             = var.reader_principal_ids
  scope                = azurerm_storage_container.models.id
  role_definition_name = "Storage Blob Data Reader"
  principal_id         = each.value
}

# The administrator uploads model files with `make imaging-models-push`; scoped to the models container, nothing else.
resource "azurerm_role_assignment" "models_uploader" {
  scope                = azurerm_storage_container.models.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = var.uploader_principal_id
  principal_type       = "User"
}

resource "azurerm_role_assignment" "studies_reader" {
  for_each             = var.reader_principal_ids
  scope                = azurerm_storage_container.studies.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = each.value
}

resource "azurerm_machine_learning_workspace" "this" {
  name                          = "mlw-${var.name}"
  location                      = var.location
  resource_group_name           = var.resource_group_name
  application_insights_id       = var.application_insights_id
  key_vault_id                  = var.key_vault_id
  storage_account_id            = azurerm_storage_account.this.id
  container_registry_id         = var.container_registry_id
  public_network_access_enabled = true # registry only; no data plane endpoints, Entra RBAC on every call
  description                   = "CareLoop Imaging Lab model registry. Research use, synthetic data only."
  tags                          = var.tags

  identity { type = "SystemAssigned" }
}

output "storage_account_name" { value = azurerm_storage_account.this.name }
output "studies_container_url" { value = "${azurerm_storage_account.this.primary_blob_endpoint}studies" }
output "models_container_url" { value = "${azurerm_storage_account.this.primary_blob_endpoint}models" }
output "ml_workspace_name" { value = azurerm_machine_learning_workspace.this.name }
output "mlflow_tracking_uri" {
  value = "azureml://${var.location}.api.azureml.ms/mlflow/v1.0${azurerm_machine_learning_workspace.this.id}"
}
