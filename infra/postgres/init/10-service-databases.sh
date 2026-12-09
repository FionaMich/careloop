#!/usr/bin/env bash
# Runs once, on the first start of the local Postgres container: one database and one pair of logins per service.
# Passwords here are local-only defaults; the cloud uses Entra ID or Key Vault secrets.
set -euo pipefail
for service in ${SERVICE_DATABASES}; do
  psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d postgres -c "CREATE DATABASE \"${service}\""
  psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$service" \
    -v service="$service" -v app_password="${service}_app_local" -v migrator_password="${service}_migrator_local" \
    -f /sql/service-roles.sql
done
