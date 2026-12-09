plugin "terraform" {
  enabled = true
  preset  = "recommended"
}

plugin "azurerm" {
  enabled = true
  version = "0.33.0"
  source  = "github.com/terraform-linters/tflint-ruleset-azurerm"
}

# Modules keep their variables, resources and outputs in one small main.tf.
rule "terraform_standard_module_structure" {
  enabled = false
}
