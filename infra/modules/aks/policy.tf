variable "workload_namespace" {
  description = "Namespace the CareLoop services run in. Image and limit rules apply here, not to Argo CD or ingress-nginx."
  type        = string
}

variable "allowed_registry_login_server" {
  description = "Only images from this registry may run in the workload namespace."
  type        = string
}

# Azure Policy for Kubernetes: the add-on installs Gatekeeper and syncs these assignments
# into constraints (allow about 15 minutes). Built-in definitions, looked up with
#   az policy definition list --query "[?contains(displayName,'Kubernetes cluster')]"
# Effect is Deny, so a non-compliant pod is refused at admission, not just reported.
locals {
  policy_definitions = "/providers/Microsoft.Authorization/policyDefinitions"
  system_namespaces  = ["kube-system", "gatekeeper-system", "azure-arc", "azure-extensions-usage-system"]
}

resource "azurerm_resource_policy_assignment" "no_privileged" {
  name                 = "k8s-no-privileged"
  display_name         = "CareLoop: no privileged containers"
  resource_id          = azurerm_kubernetes_cluster.this.id
  policy_definition_id = "${local.policy_definitions}/95edb821-ddaf-4404-9732-666045e056b4"

  parameters = jsonencode({
    effect             = { value = "Deny" }
    excludedNamespaces = { value = local.system_namespaces }
  })
}

# This definition denies a container that has no limits, or limits above the ceilings below.
resource "azurerm_resource_policy_assignment" "limits_required" {
  name                 = "k8s-limits-required"
  display_name         = "CareLoop: CPU and memory limits required"
  resource_id          = azurerm_kubernetes_cluster.this.id
  policy_definition_id = "${local.policy_definitions}/e345eecc-fa47-480f-9e88-67dcc122b164"

  parameters = jsonencode({
    effect             = { value = "Deny" }
    cpuLimit           = { value = "1" }
    memoryLimit        = { value = "1Gi" }
    excludedNamespaces = { value = local.system_namespaces }
    namespaces         = { value = [var.workload_namespace] }
  })
}

resource "azurerm_resource_policy_assignment" "allowed_registry" {
  name                 = "k8s-allowed-registry"
  display_name         = "CareLoop: images only from our registry"
  resource_id          = azurerm_kubernetes_cluster.this.id
  policy_definition_id = "${local.policy_definitions}/febd0533-8e55-448f-b837-bd0e06f16469"

  parameters = jsonencode({
    effect = { value = "Deny" }
    # Our registry, plus cert-manager's ACME solver pod, which it starts in the workload namespace for HTTP-01.
    allowedContainerImagesRegex = { value = "^(${replace(var.allowed_registry_login_server, ".", "\\.")}/.+|quay\\.io/jetstack/cert-manager-acmesolver:.+)$" }
    excludedNamespaces          = { value = local.system_namespaces }
    namespaces                  = { value = [var.workload_namespace] }
  })
}
