# One managed identity per service, trusted only by the Kubernetes service account of the
# same name. A service can read Key Vault secrets and use Service Bus, and nothing else.
# Entra database logins for these identities are created in the Postgres post-step.
resource "azurerm_user_assigned_identity" "service" {
  for_each            = toset(var.services)
  name                = "id-${each.value}-${local.base}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

resource "azurerm_federated_identity_credential" "service" {
  for_each            = toset(var.services)
  name                = "aks-${each.value}"
  resource_group_name = azurerm_resource_group.this.name
  parent_id           = azurerm_user_assigned_identity.service[each.value].id
  issuer              = module.aks.oidc_issuer_url
  subject             = "system:serviceaccount:${var.workload_namespace}:${each.value}"
  audience            = ["api://AzureADTokenExchange"]
}

resource "azurerm_role_assignment" "service_key_vault" {
  for_each             = toset(var.services)
  scope                = module.keyvault.id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.service[each.value].principal_id
}

locals {
  service_bus_roles = {
    for pair in setproduct(var.services, ["Azure Service Bus Data Sender", "Azure Service Bus Data Receiver"]) :
    "${pair[0]}/${pair[1]}" => { service = pair[0], role = pair[1] }
  }
}

resource "azurerm_role_assignment" "service_bus" {
  for_each             = local.service_bus_roles
  scope                = module.messaging.id
  role_definition_name = each.value.role
  principal_id         = azurerm_user_assigned_identity.service[each.value.service].principal_id
}

# The human administrator may write secrets (the assistant's Anthropic key) by hand; services only read.
resource "azurerm_role_assignment" "admin_key_vault" {
  scope                = module.keyvault.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = var.admin_object_id
}

# The OpenTelemetry collector reads the Application Insights connection string from Key Vault with its own
# identity, so the exporter's secret never sits in Git or in a plain Kubernetes Secret written by hand.
resource "azurerm_user_assigned_identity" "collector" {
  name                = "id-otel-collector-${local.base}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

resource "azurerm_federated_identity_credential" "collector" {
  name                = "aks-otel-collector"
  resource_group_name = azurerm_resource_group.this.name
  parent_id           = azurerm_user_assigned_identity.collector.id
  issuer              = module.aks.oidc_issuer_url
  subject             = "system:serviceaccount:observability:otel-collector"
  audience            = ["api://AzureADTokenExchange"]
}

resource "azurerm_role_assignment" "collector_key_vault" {
  scope                = module.keyvault.id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.collector.principal_id
}

# KEDA's operator reads queue depth to scale workers. It gets its own identity, trusted only by its own service account,
# with Manage rights (Data Owner) on the work queues alone, so it never holds a service's Key Vault or Blob access.
resource "azurerm_user_assigned_identity" "keda" {
  name                = "id-keda-${local.base}"
  location            = var.location
  resource_group_name = azurerm_resource_group.this.name
  tags                = local.tags
}

resource "azurerm_federated_identity_credential" "keda" {
  name                = "aks-keda-operator"
  resource_group_name = azurerm_resource_group.this.name
  parent_id           = azurerm_user_assigned_identity.keda.id
  issuer              = module.aks.oidc_issuer_url
  subject             = "system:serviceaccount:kube-system:keda-operator"
  audience            = ["api://AzureADTokenExchange"]
}

resource "azurerm_role_assignment" "keda_queue" {
  for_each             = module.messaging.queue_ids
  scope                = each.value
  role_definition_name = "Azure Service Bus Data Owner"
  principal_id         = azurerm_user_assigned_identity.keda.principal_id
}
