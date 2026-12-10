variable "name" {
  description = "Globally unique namespace name."
  type        = string
}
variable "location" { type = string }
variable "resource_group_name" { type = string }
variable "tags" { type = map(string) }

variable "topics" {
  description = "One topic per service event exchange."
  type        = list(string)
}

variable "subscriptions" {
  description = "Subscription names per topic. Mirrors each service's Inbox in Program.cs; the identities can only send and receive, so Terraform creates these."
  type        = map(list(string))
}

locals {
  subscriptions = { for pair in flatten([for topic, subs in var.subscriptions : [for sub in subs : { topic = topic, sub = sub }]]) : "${pair.topic}/${pair.sub}" => pair }
}

# Basic supports queues only. The services publish to topics, so Standard is the cheapest SKU that works.
# Shared access keys are off: services authenticate with their workload identity.
resource "azurerm_servicebus_namespace" "this" {
  name                = var.name
  location            = var.location
  resource_group_name = var.resource_group_name
  sku                 = "Standard"
  local_auth_enabled  = false
  minimum_tls_version = "1.2"
  tags                = var.tags
}

# Duplicate detection backs the idempotent consumer rule; it needs a message id set by the outbox.
resource "azurerm_servicebus_topic" "this" {
  for_each                                = toset(var.topics)
  name                                    = each.value
  namespace_id                            = azurerm_servicebus_namespace.this.id
  requires_duplicate_detection            = true
  duplicate_detection_history_time_window = "PT10M"
  default_message_ttl                     = "P1D"
}

# Dead-lettering on expiry keeps a missed event visible instead of silently dropping it.
resource "azurerm_servicebus_subscription" "this" {
  for_each                             = local.subscriptions
  name                                 = each.value.sub
  topic_id                             = azurerm_servicebus_topic.this[each.value.topic].id
  max_delivery_count                   = 10
  dead_lettering_on_message_expiration = true
  lock_duration                        = "PT1M"
}

output "id" { value = azurerm_servicebus_namespace.this.id }
output "fqdn" { value = "${azurerm_servicebus_namespace.this.name}.servicebus.windows.net" }
