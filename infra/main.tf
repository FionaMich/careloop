data "azurerm_client_config" "current" {}

locals {
  location_short = lookup({
    eastus2        = "eus2"
    centralus      = "cus"
    northcentralus = "ncus"
    westus3        = "wus3"
  }, var.location)

  # Azure CAF abbreviations: rg, vnet, snet, aks, psql, sbns, cr, kv, log, appi.
  base = "careloop-${var.environment}-${local.location_short}"
  uniq = substr(sha1(var.subscription_id), 0, 4) # globally unique names need a stable suffix

  naming = {
    resource_group = "rg-${local.base}"
    network        = local.base
    aks            = "aks-${local.base}"
    postgres       = "psql-${local.base}-${local.uniq}"
    servicebus     = "sbns-${local.base}-${local.uniq}"
    registry       = "crcareloop${var.environment}${local.location_short}${local.uniq}"
    key_vault      = "kv-careloop-${var.environment}-${local.uniq}"
    observability  = local.base
    budget         = local.base
    imaging        = "careloop${var.environment}${local.location_short}${local.uniq}"
  }

  tags = {
    product       = "careloop"
    environment   = var.environment
    owner         = var.owner
    "cost-centre" = var.cost_centre
  }
}

# scripts/github-oidc.sh creates this group first, because the CI identity needs rights on it
# before Terraform can run. This block adopts it into state on the first apply.
import {
  to = azurerm_resource_group.this
  id = "/subscriptions/${var.subscription_id}/resourceGroups/${local.naming.resource_group}"
}

resource "azurerm_resource_group" "this" {
  name     = local.naming.resource_group
  location = var.location
  tags     = local.tags
}

module "network" {
  source              = "./modules/network"
  name                = local.naming.network
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  address_space       = var.vnet_address_space
  hub_vnet_id         = var.hub_vnet_id
  tags                = local.tags
}

module "observability" {
  source              = "./modules/observability"
  name                = local.naming.observability
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  daily_cap_gb        = var.log_daily_cap_gb
  tags                = local.tags
}

module "registry" {
  source              = "./modules/registry"
  name                = local.naming.registry
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

module "keyvault" {
  source                     = "./modules/keyvault"
  name                       = local.naming.key_vault
  location                   = var.location
  resource_group_name        = azurerm_resource_group.this.name
  tenant_id                  = var.tenant_id
  allowed_ips                = var.key_vault_allowed_ips
  private_endpoint_subnet_id = module.network.private_endpoint_subnet_id
  private_dns_zone_id        = module.network.private_dns_zone_ids["keyvault"]
  tags                       = local.tags
}

module "postgres" {
  source                     = "./modules/postgres"
  name                       = local.naming.postgres
  location                   = var.location
  resource_group_name        = azurerm_resource_group.this.name
  tenant_id                  = var.tenant_id
  databases                  = toset(var.services)
  entra_admin_object_id      = var.admin_object_id
  entra_admin_name           = var.admin_principal_name
  entra_admin_type           = var.admin_principal_type
  private_endpoint_subnet_id = module.network.private_endpoint_subnet_id
  private_dns_zone_id        = module.network.private_dns_zone_ids["postgres"]
  tags                       = local.tags
}

module "messaging" {
  source              = "./modules/messaging"
  name                = local.naming.servicebus
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  topics              = var.topics
  subscriptions       = var.subscriptions
  queues              = var.enable_imaging ? ["imaging.studies"] : []
  tags                = local.tags
}

module "aks" {
  source                        = "./modules/aks"
  name                          = local.naming.aks
  location                      = var.location
  resource_group_name           = azurerm_resource_group.this.name
  tenant_id                     = var.tenant_id
  subnet_id                     = module.network.aks_subnet_id
  kubernetes_version            = var.kubernetes_version
  system_vm_size                = var.system_vm_size
  user_vm_size                  = var.user_vm_size
  user_pool_max_count           = var.user_pool_max_count
  api_authorized_ip_ranges      = var.api_authorized_ip_ranges
  acr_id                        = module.registry.id
  log_analytics_workspace_id    = module.observability.log_analytics_workspace_id
  enable_container_insights     = var.enable_container_insights
  deployer_object_id            = data.azurerm_client_config.current.object_id
  admin_object_id               = var.admin_object_id
  workload_namespace            = var.workload_namespace
  allowed_registry_login_server = module.registry.login_server
  tags                          = local.tags
}

# v2 Imaging Lab: study images and the model registry. Set enable_imaging = false to skip in a market
# pack that has no lab.
module "imaging" {
  source                  = "./modules/imaging"
  count                   = var.enable_imaging ? 1 : 0
  name                    = local.naming.imaging
  location                = var.location
  resource_group_name     = azurerm_resource_group.this.name
  key_vault_id            = module.keyvault.id
  application_insights_id = module.observability.app_insights_id
  container_registry_id   = module.registry.id
  reader_principal_ids    = { for k, v in azurerm_user_assigned_identity.service : k => v.principal_id if k == "imaging" }
  uploader_principal_id   = var.admin_object_id
  tags                    = local.tags
}

module "budget" {
  source            = "./modules/budget"
  name              = local.naming.budget
  resource_group_id = azurerm_resource_group.this.id
  amount            = var.budget_amount
  start_date        = var.budget_start_date
  contact_email     = var.budget_email
}

# The deploy workflow pushes images, and Contributor does not include AcrPush.
resource "azurerm_role_assignment" "deployer_acr_push" {
  scope                = module.registry.id
  role_definition_name = "AcrPush"
  principal_id         = data.azurerm_client_config.current.object_id
}
