output "resource_group_name" { value = azurerm_resource_group.this.name }
output "aks_name" { value = module.aks.name }
output "acr_name" { value = module.registry.name }
output "acr_login_server" { value = module.registry.login_server }
output "key_vault_name" { value = module.keyvault.name }
output "key_vault_uri" { value = module.keyvault.vault_uri }
output "servicebus_fqdn" { value = module.messaging.fqdn }
output "postgres_fqdn" { value = module.postgres.fqdn }

output "service_identity_client_ids" {
  description = "Put each value in the service chart as the azure.workload.identity/client-id annotation."
  value       = { for k, v in azurerm_user_assigned_identity.service : k => v.client_id }
}

output "app_insights_connection_string" {
  value     = module.observability.app_insights_connection_string
  sensitive = true
}

output "collector_identity_client_id" {
  description = "Annotate the otel-collector service account in deploy/observability/collector.yaml with this value."
  value       = azurerm_user_assigned_identity.collector.client_id
}

output "imaging_studies_container_url" { value = try(module.imaging[0].studies_container_url, null) }
output "imaging_mlflow_tracking_uri" { value = try(module.imaging[0].mlflow_tracking_uri, null) }
output "keda_identity_client_id" {
  description = "Put this in a worker chart's TriggerAuthentication identityId so KEDA reads queue depth with its own identity."
  value       = azurerm_user_assigned_identity.keda.client_id
}
