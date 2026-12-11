variable "subscription_id" {
  description = "Azure subscription id. Supplied as TF_VAR_subscription_id, not committed."
  type        = string
}

variable "tenant_id" {
  description = "Entra tenant id. Supplied as TF_VAR_tenant_id, not committed."
  type        = string
}

variable "location" {
  description = "Azure region. US regions only (residency rule)."
  type        = string
  default     = "eastus2"

  validation {
    condition     = contains(["eastus2", "centralus", "northcentralus", "westus3"], var.location)
    error_message = "Use a US region that the naming map in main.tf knows about."
  }
}

variable "environment" {
  type    = string
  default = "dev"
}

variable "owner" {
  type    = string
  default = "fiona"
}

variable "cost_centre" {
  type    = string
  default = "careloop-portfolio"
}

variable "admin_object_id" {
  description = "Entra object id of the human administrator. Becomes the Postgres Entra admin and an AKS RBAC cluster admin. Supplied as TF_VAR_admin_object_id."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-f]{8}-([0-9a-f]{4}-){3}[0-9a-f]{12}$", var.admin_object_id))
    error_message = "admin_object_id must be a GUID."
  }
}

variable "admin_principal_name" {
  description = "Display name or UPN of admin_object_id (Postgres needs it). Supplied as TF_VAR_admin_principal_name."
  type        = string
}

variable "admin_principal_type" {
  type    = string
  default = "User"

  validation {
    condition     = contains(["User", "Group", "ServicePrincipal"], var.admin_principal_type)
    error_message = "Must be User, Group or ServicePrincipal."
  }
}

variable "budget_email" {
  description = "Where budget alerts go. Supplied as TF_VAR_budget_email, not committed."
  type        = string
}

variable "budget_amount" {
  type    = number
  default = 150
}

variable "budget_start_date" {
  description = "First day of a month, RFC 3339. Azure rejects any other day."
  type        = string
  default     = "2026-12-01T00:00:00Z"
}

variable "vnet_address_space" {
  type    = string
  default = "10.40.0.0/16"
}

variable "hub_vnet_id" {
  description = "Resource id of the hub VNet once the azure-platform landing zone exists. Null means no peering."
  type        = string
  default     = null
}

variable "kubernetes_version" {
  description = "Minor version. AKS applies the latest patch."
  type        = string
  default     = "1.35"
}

variable "system_vm_size" {
  description = "B-series is restricted on the trial subscription; D2as_v7 is the cheapest 2 vCPU, 8 GB size that was unrestricted when checked."
  type        = string
  default     = "Standard_D2as_v7"
}

variable "user_vm_size" {
  type    = string
  default = "Standard_D2as_v7"
}

variable "user_pool_max_count" {
  description = "Trial quota is 4 vCPUs in total: one 2 vCPU system node plus one 2 vCPU user node. Raise after the subscription upgrade."
  type        = number
  default     = 1
}

variable "api_authorized_ip_ranges" {
  description = "CIDRs allowed to reach the Kubernetes API (Fiona's workstation). Empty means open to the internet, still behind Entra RBAC."
  type        = list(string)
  default     = []
}

variable "key_vault_allowed_ips" {
  description = "Public IPs that may reach Key Vault, for putting secrets in by hand. Empty keeps the vault private-endpoint only."
  type        = list(string)
  default     = []
}

variable "log_daily_cap_gb" {
  type    = number
  default = 0.5
}

variable "enable_container_insights" {
  description = "Container Insights bills per GB ingested. Off by default to keep the cost down."
  type        = bool
  default     = false
}

variable "services" {
  description = "Services that own a database and a workload identity. Gateway has neither."
  type        = list(string)
  default     = ["care-record", "readings", "care-coordination", "epic-integration", "assistant", "imaging"]
}

variable "topics" {
  description = "Service Bus topics, one per service event exchange."
  type        = list(string)
  default     = ["careloop.care-record", "careloop.readings", "careloop.care-coordination"]
}

variable "subscriptions" {
  description = "Service Bus subscriptions per topic, one per consuming service inbox (see each service's Program.cs)."
  type        = map(list(string))
  default = {
    "careloop.care-record" = ["readings.care-record", "care-coordination.inbox"]
    "careloop.readings"    = ["care-coordination.inbox"]
  }
}

variable "workload_namespace" {
  description = "Kubernetes namespace the services run in. Federated credentials and the policy scope depend on it."
  type        = string
  default     = "careloop"
}

variable "enable_imaging" {
  description = "Create the Imaging Lab study container and Azure Machine Learning registry workspace."
  type        = bool
  default     = true
}
