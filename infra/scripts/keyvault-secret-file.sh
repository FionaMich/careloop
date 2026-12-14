#!/usr/bin/env bash
# Writes a file (such as a multi-line PEM key) into the private-endpoint-only Key Vault from a short-lived pod inside
# the cluster, like keyvault-secret.sh. The file is JSON-encoded here into one line and travels over stdin only: it is
# never an argument, an environment variable or a line in this repository.
#   infra/scripts/keyvault-secret-file.sh <vault name> <secret name> <file>
# Needs: az logged in as the Key Vault Secrets Officer, KUBECONFIG pointing at the cluster, python3.
set -euo pipefail
vault=$1; name=$2; file=$3
test -r "$file" || { echo "cannot read $file"; exit 1; }
token=$(az account get-access-token --resource https://vault.azure.net --query accessToken -o tsv)
body=$(python3 -c 'import json, sys; print(json.dumps({"value": open(sys.argv[1]).read()}))' "$file")
printf '%s\n%s\n' "$token" "$body" | kubectl run kv-secret-file --rm -i --restart=Never --quiet \
  --image=curlimages/curl:8.11.1 --namespace default -- sh -c '
    read -r tok; read -r body
    code=$(printf "%s" "$body" | curl -s -o /tmp/out -w "%{http_code}" -X PUT \
      "https://'"$vault"'.vault.azure.net/secrets/'"$name"'?api-version=7.4" \
      -H "Authorization: Bearer $tok" -H "Content-Type: application/json" --data-binary @-)
    if [ "$code" = "200" ]; then echo "secret '"$name"' written"; else echo "failed with HTTP $code"; exit 1; fi'
