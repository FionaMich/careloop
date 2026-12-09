#!/usr/bin/env bash
# Proves the service template: generates a throwaway service, builds it with its tests, renders its Helm chart,
# then removes every file it created and restores CareLoop.sln.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
name="zz-template-check"
backup="$(mktemp)"
cp CareLoop.sln "$backup"
cleanup() {
  cd "$root"
  cp "$backup" CareLoop.sln
  rm -rf "services/$name" "deploy/charts/$name" "$backup"
}
trap cleanup EXIT

scripts/new-service.sh "$name"
dotnet build "$(ls services/"$name"/tests/*/*.csproj)" -c Release --nologo -warnaserror
helm="${HELM:-helm}"
if "$helm" version >/dev/null 2>&1; then
  "$helm" lint "deploy/charts/$name" --set image.tag=check
  rendered="$("$helm" template "$name" "deploy/charts/$name" --set image.tag=check --set keda.enabled=true)"
  # The chart contract in deploy/README.md: named service account with workload identity, limits, non-root.
  for expected in "kind: ServiceAccount" "serviceAccountName: $name" "azure.workload.identity/client-id" "kind: Rollout" "limits:" "runAsNonRoot: true"; do
    grep -q "$expected" <<<"$rendered" || { echo "chart contract broken: missing '$expected'" >&2; exit 1; }
  done
else
  echo "helm not runnable; chart not checked (set HELM=/path/to/helm)"
fi
echo "template check passed"
