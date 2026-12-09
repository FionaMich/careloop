variable "name" { type = string }
variable "resource_group_id" { type = string }
variable "amount" { type = number }
variable "start_date" { type = string }
variable "contact_email" { type = string }

# Scoped to the resource group: the CI identity holds Contributor there and cannot write
# subscription-level budgets. Add a subscription budget by hand in the portal as a second net.
resource "azurerm_consumption_budget_resource_group" "this" {
  name              = "budget-${var.name}"
  resource_group_id = var.resource_group_id
  amount            = var.amount
  time_grain        = "Monthly"

  time_period {
    start_date = var.start_date
  }

  dynamic "notification" {
    for_each = [
      { threshold = 25, type = "Actual" },
      { threshold = 50, type = "Actual" },
      { threshold = 80, type = "Actual" },
      { threshold = 100, type = "Actual" },
      { threshold = 100, type = "Forecasted" },
    ]
    content {
      enabled        = true
      threshold      = notification.value.threshold
      threshold_type = notification.value.type
      operator       = "GreaterThan"
      contact_emails = [var.contact_email]
    }
  }
}
