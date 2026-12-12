# Signing keys for Microsoft Entra Verified ID (clinician licence credentials, section 19).
# Kept apart from the service vault on purpose: Verified ID reaches its keys from Microsoft's own
# service over the public endpoint and only supports access policies, while the service vault stays
# private-endpoint only with role-based access. This vault holds keys only, never secrets.
variable "verified_id_admin_object_id" {
  description = "Entra object ID of the Verified ID administrator, who creates the authority's signing key."
  type        = string
  default     = ""
}

# Object ID of the "Verifiable Credentials Service" principal, created in the tenant by the onboarding call.
variable "verified_id_service_object_id" {
  type    = string
  default = ""
}

resource "azurerm_key_vault" "verified_id" {
  count                         = var.verified_id_admin_object_id == "" ? 0 : 1
  name                          = "kv-careloop-vid-${local.uniq}"
  location                      = var.location
  resource_group_name           = azurerm_resource_group.this.name
  tenant_id                     = var.tenant_id
  sku_name                      = "standard"
  rbac_authorization_enabled    = false
  soft_delete_retention_days    = 7
  purge_protection_enabled      = false
  public_network_access_enabled = true
  tags                          = local.tags

  access_policy {
    tenant_id       = var.tenant_id
    object_id       = var.verified_id_admin_object_id
    key_permissions = ["Create", "Delete", "Get", "List", "Sign", "Update"]
  }

  access_policy {
    tenant_id       = var.tenant_id
    object_id       = var.verified_id_service_object_id
    key_permissions = ["Get", "Sign"]
  }
}

output "verified_id_key_vault" {
  value = one(azurerm_key_vault.verified_id[*].vault_uri)
}
