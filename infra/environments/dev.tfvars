# Non-secret settings for dev. These values are supplied as TF_VAR_* variables, never committed:
#   subscription_id, tenant_id, admin_object_id, admin_principal_name, budget_email
# (the workflows read them from GitHub repository variables).

environment = "dev"
location    = "centralus"

# Checked 2026-12-09 with the az CLI on the trial subscription: in eastus2 the B-series sizes are
# restricted and so is PostgreSQL Flexible Server ("Subscriptions are restricted from provisioning
# in this region"). Re-run these after the upgrade and, if the restriction stays, switch to the
# paired region, where both were available:
#   location = "centralus"
#   az postgres flexible-server list-skus -l eastus2 --query "[0].reason"
#   az vm list-skus -l eastus2 --size Standard_B2 --all -o table

owner       = "fiona"
cost_centre = "careloop-portfolio"

budget_amount     = 150
budget_start_date = "2026-12-01T00:00:00Z"

kubernetes_version  = "1.35"
system_vm_size      = "Standard_D2as_v7"
user_vm_size        = "Standard_D2as_v7"
user_pool_max_count = 1

# Add your workstation's public IP as "x.x.x.x/32" to reach the Kubernetes API and put secrets in Key Vault.
api_authorized_ip_ranges = []
key_vault_allowed_ips    = []

# Verified ID (section 19): the administrator who creates the signing key, and the tenant's
# "Verifiable Credentials Service" principal. Object IDs, not secrets.
verified_id_admin_object_id   = "c4a41110-e2f6-4683-b215-abb3a7dee457"
verified_id_service_object_id = "3c3fa226-3e0a-4b76-beb6-83e1900edc6e"
