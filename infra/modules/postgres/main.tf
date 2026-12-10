variable "name" {
  description = "Globally unique server name."
  type        = string
}
variable "location" { type = string }
variable "resource_group_name" { type = string }
variable "tenant_id" { type = string }
variable "tags" { type = map(string) }
variable "private_endpoint_subnet_id" { type = string }
variable "private_dns_zone_id" { type = string }
variable "databases" { type = set(string) }

variable "entra_admin_object_id" { type = string }
variable "entra_admin_name" { type = string }
variable "entra_admin_type" { type = string }

variable "sku_name" {
  type    = string
  default = "B_Standard_B1ms"
}

variable "postgres_version" {
  type    = string
  default = "16"
}

# One server, one database per service (ADR on when to split). Entra sign-in only: there is
# no administrator password to store, rotate or leak.
resource "azurerm_postgresql_flexible_server" "this" {
  name                          = var.name
  location                      = var.location
  resource_group_name           = var.resource_group_name
  version                       = var.postgres_version
  sku_name                      = var.sku_name
  storage_mb                    = 32768
  backup_retention_days         = 7
  geo_redundant_backup_enabled  = false
  public_network_access_enabled = false
  tags                          = var.tags

  authentication {
    active_directory_auth_enabled = true
    password_auth_enabled         = false
    tenant_id                     = var.tenant_id
  }

  lifecycle {
    ignore_changes = [zone] # Azure picks the zone; pinning it later would force a replacement
  }
}

resource "azurerm_postgresql_flexible_server_active_directory_administrator" "this" {
  server_name         = azurerm_postgresql_flexible_server.this.name
  resource_group_name = var.resource_group_name
  tenant_id           = var.tenant_id
  object_id           = var.entra_admin_object_id
  principal_name      = var.entra_admin_name
  principal_type      = var.entra_admin_type

  # Azure stores principal_name truncated to 64 characters, so a long UPN would force a
  # destroy-and-recreate on every apply (and the delete times out). The object id is the identity.
  lifecycle {
    ignore_changes = [principal_name]
  }
}

# Databases are created through the Azure management API, so GitHub runners can do it.
# Roles and grants need a SQL connection to a private endpoint and are NOT done here: see
# infra/README.md "Postgres post-step" and infra/scripts/postgres-roles.sql.
resource "azurerm_postgresql_flexible_server_database" "this" {
  for_each  = var.databases
  name      = each.value
  server_id = azurerm_postgresql_flexible_server.this.id
  collation = "en_US.utf8"
  charset   = "UTF8"
}

resource "azurerm_private_endpoint" "this" {
  name                = "pep-${var.name}"
  location            = var.location
  resource_group_name = var.resource_group_name
  subnet_id           = var.private_endpoint_subnet_id
  tags                = var.tags

  private_service_connection {
    name                           = "psc-${var.name}"
    private_connection_resource_id = azurerm_postgresql_flexible_server.this.id
    subresource_names              = ["postgresqlServer"]
    is_manual_connection           = false
  }

  private_dns_zone_group {
    name                 = "default"
    private_dns_zone_ids = [var.private_dns_zone_id]
  }
}

output "id" { value = azurerm_postgresql_flexible_server.this.id }
output "fqdn" { value = azurerm_postgresql_flexible_server.this.fqdn }
