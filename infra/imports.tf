# Adopt resources that were created by hand before Terraform declared them, so apply does not fail with 409 Conflict.

# Storage Blob Data Contributor on the models container for the admin user, granted manually on 2026-12-11 so
# `make imaging-models-push` could upload weights before the pipeline ran.
import {
  to = module.imaging[0].azurerm_role_assignment.models_uploader
  id = "/subscriptions/9bd72bea-4dd0-4233-b988-352e44ab00af/resourceGroups/rg-careloop-dev-cus/providers/Microsoft.Storage/storageAccounts/stcareloopdevcus8a56/blobServices/default/containers/models/providers/Microsoft.Authorization/roleAssignments/b2f20d4b-ce6d-4057-bebf-502d53d9ce02"
}
