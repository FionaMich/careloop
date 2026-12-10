#!/usr/bin/env bash
# Postgres post-step: create one Entra-backed login per service, from inside the cluster, because the server
# has no public endpoint. Runs infra/scripts/postgres-roles.sql for each service as the Entra administrator
# (the person signed in to `az`). The token lives an hour and is passed to a short-lived pod; nothing is stored.
#
#   infra/scripts/postgres-roles.sh <postgres fqdn> <identity suffix, e.g. careloop-dev-cus> [service ...]
set -euo pipefail
host=$1; suffix=$2; shift 2
services=("$@"); [ ${#services[@]} -gt 0 ] || services=(care-record readings care-coordination epic-integration assistant)
user=$(az ad signed-in-user show --query userPrincipalName -o tsv)
token=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)
sql=$(cat "$(dirname "$0")/postgres-roles.sql")
script=""
for svc in "${services[@]}"; do
  script+="\\set svc $svc
\\set ident id-$svc-$suffix
\\connect postgres
$sql
"
done
kubectl run psql-roles --rm -i --restart=Never --image=postgres:17 --namespace default \
  --env "PGPASSWORD=$token" --env "PGSSLMODE=require" \
  --command -- psql -v ON_ERROR_STOP=0 -h "$host" -U "$user" -d postgres <<<"$script"
