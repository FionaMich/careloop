# CareLoop infrastructure (Terraform)

One resource group per environment in a US region, holding a spoke network, an AKS cluster, PostgreSQL, Service Bus, a container registry, Key Vault and monitoring. Only `dev` exists.

## First run, in order

Day 3 is meant to be "run the workflow". These steps are done once, by you, from your own terminal after `az login`.

1. `infra/scripts/bootstrap-state.sh` creates the state storage account and registers the resource providers. It prints three `gh variable set` commands.
2. `infra/scripts/github-oidc.sh` creates the resource group, two Entra app registrations (plan and deploy) with their federated credentials and role assignments, and prints more `gh variable set` commands.
3. In the GitHub repository settings, create the environment `production` and add yourself as a required reviewer.
4. Merge to `main` (or run the `deploy` workflow by hand). Approve the `production` job. Terraform applies, Argo CD is installed, images are built and signed, and the tags are committed.

Variables the workflows read: `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_CLIENT_ID_PLAN`, `AZURE_CLIENT_ID_DEPLOY`, `TFSTATE_RESOURCE_GROUP`, `TFSTATE_STORAGE_ACCOUNT`, `TFSTATE_CONTAINER`, `ADMIN_OBJECT_ID`, `ADMIN_PRINCIPAL_NAME`, `BUDGET_EMAIL`. All are identifiers, not secrets. Personal values stay out of the public repository by living only in these variables.

## Layout

| Path | What it holds |
| --- | --- |
| `versions.tf`, `backend.tf` | Provider pin (azurerm 4.x) and the state backend, configured with `-backend-config`. |
| `main.tf` | Naming, tags and the wiring of the modules. |
| `workload-identity.tf` | One managed identity per service, with Key Vault and Service Bus roles. |
| `modules/` | `network`, `aks`, `postgres`, `messaging`, `registry`, `observability`, `keyvault`, `budget`. |
| `environments/dev.tfvars` | The non-secret settings for dev. |
| `scripts/` | The two one-off scripts and the Postgres role template. |

## Cost controls

AKS control plane on the Free tier, one system node, a user pool that scales to zero, PostgreSQL Burstable B1ms, Service Bus Standard (Basic has no topics), container registry Basic, Log Analytics capped at 0.5 GB a day with 30 days retention, Container Insights off. A budget of USD 150 a month alerts at 25, 50, 80 and 100 percent actual and 100 percent forecast. To stop spending, run `terraform destroy -var-file=environments/dev.tfvars` locally; Key Vault and the state account are the only things worth keeping.

## Joining the hub network later

Set `hub_vnet_id` to the landing zone hub. The spoke side of the peering is created; the hub side belongs to the `azure-platform` repository.

## Postgres post-step (not Terraform)

Terraform creates the server and one empty database per service through the Azure management API, which works from a GitHub runner. It does not create database logins. That needs a SQL connection, and the server has no public endpoint, so a runner outside the VNet cannot reach it. `infra/scripts/postgres-roles.sh <postgres fqdn> <identity suffix>` does it from a short-lived pod in the cluster with the signed-in administrator's token (needs `kubectl` access). By hand, once per service, as the Entra administrator:

1. Get a token: `export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)`.
2. Reach the private endpoint from inside the VNet, for example from a temporary pod: `az aks command invoke -g rg-careloop-dev-cus -n aks-careloop-dev-cus --command "kubectl run psql --rm -i --restart=Never --image=postgres:16 --env PGPASSWORD=... -- psql ..."`, or from a short-lived jump VM in the spoke.
3. Run `infra/scripts/postgres-roles.sql` with `svc` and `ident` set for each service. It creates an Entra-backed login for the service's managed identity with rights on its own database only. There is no password to store.

## What is deliberately left out

- Private endpoints for Service Bus and the container registry. Both need the Premium SKU, which costs many times more. Both are reachable by name but accept only Entra sign-in (shared keys and the admin user are off).
- A subscription-wide budget. The CI identity holds rights on the resource group only, so the budget is scoped there.
- Container Insights, until the cost is justified (`enable_container_insights`).
