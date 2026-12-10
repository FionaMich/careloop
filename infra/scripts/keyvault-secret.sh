#!/usr/bin/env bash
# Writes one secret into the private-endpoint-only Key Vault from a short-lived pod inside the cluster, using the
# signed-in administrator's token. The value is typed at the prompt and travels over stdin only: it is never an
# argument, an environment variable or a line in this repository.
#   infra/scripts/keyvault-secret.sh <vault name> <secret name>
# Needs: az logged in as the Key Vault Secrets Officer, KUBECONFIG pointing at the cluster.
set -euo pipefail
vault=$1; name=$2
read -rsp "Value for $name (not echoed): " value; echo
token=$(az account get-access-token --resource https://vault.azure.net --query accessToken -o tsv)
printf '%s\n%s\n' "$token" "$value" | kubectl run kv-secret-set --rm -i --restart=Never --quiet \
  --image=curlimages/curl:8.11.1 --namespace default -- sh -c '
    read -r tok; read -r val
    code=$(printf "{\"value\":\"%s\"}" "$val" | curl -s -o /tmp/out -w "%{http_code}" -X PUT \
      "https://'"$vault"'.vault.azure.net/secrets/'"$name"'?api-version=7.4" \
      -H "Authorization: Bearer $tok" -H "Content-Type: application/json" --data-binary @-)
    if [ "$code" = "200" ]; then echo "secret '"$name"' written"; else echo "failed with HTTP $code"; cat /tmp/out; exit 1; fi'
