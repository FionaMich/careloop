#!/usr/bin/env bash
# Generates a service from templates/careloop-service: API project, tests, Dockerfile, Helm chart and the
# initial migration, and adds both projects to CareLoop.sln. Usage: scripts/new-service.sh care-record
set -euo pipefail
name="${1:?usage: new-service.sh <kebab-case-name>}"
[[ "$name" =~ ^[a-z][a-z0-9]*(-[a-z][a-z0-9]*)*$ ]] || { echo "service name must be kebab-case, for example care-record" >&2; exit 1; }
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
[ ! -e "services/$name" ] || { echo "services/$name already exists" >&2; exit 1; }

# A private template hive keeps the install out of the user's global dotnet new state.
hive="$root/artifacts/template-hive"
dotnet new install "$root/templates/careloop-service" --force --debug:custom-hive "$hive" >/dev/null
dotnet new careloop-service -n "$name" -o "$root" --debug:custom-hive "$hive"

src="$(ls services/"$name"/src/*/*.csproj)"
tests="$(ls services/"$name"/tests/*/*.csproj)"
dotnet sln CareLoop.sln add --solution-folder "$name" "$src" "$tests"
dotnet tool restore >/dev/null
dotnet build "$src" --nologo -v q
dotnet ef migrations add Initial --project "$src" --output-dir Infrastructure/Migrations --no-build
echo "generated services/$name and deploy/charts/$name"
