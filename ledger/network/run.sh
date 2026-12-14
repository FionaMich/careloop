#!/usr/bin/env bash
# Start the four-organisation care network, deploy the chaincode, run the journey in scripts/smoke.sh, then tear it all
# down. Needs Docker and a built chaincode (make chain). Pulls about 1.5 GB of Fabric images on first run, so CI runs it.
set -euo pipefail
cd "$(dirname "$0")"
export FABRIC_VERSION=${FABRIC_VERSION:-2.5}

tools() { docker run --rm -u "$(id -u):$(id -g)" -v "$PWD:/work" -w /work -e FABRIC_CFG_PATH=/work "hyperledger/fabric-tools:$FABRIC_VERSION" "$@"; }
cleanup() {
  local status=$?
  [ $status -eq 0 ] || docker compose logs --tail 100 > network-logs.txt 2>&1 || true
  docker compose down -v --remove-orphans > /dev/null 2>&1 || true
  docker ps -aq --filter name=dev-peer | xargs -r docker rm -f > /dev/null 2>&1 || true
  docker images -q --filter 'reference=dev-peer*' | xargs -r docker rmi -f > /dev/null 2>&1 || true
  exit $status
}
trap cleanup EXIT

rm -rf crypto cc channel.block
tools cryptogen generate --config=crypto-config.yaml --output=crypto
tools configtxgen -profile CareNetwork -outputBlock channel.block -channelID carenetwork
mkdir -p cc/dist
cp ../chaincode/package.json ../chaincode/package-lock.json cc/
cp ../chaincode/dist/*.js cc/dist/
cp ../chaincode/collections_config.json cc/collections.json

docker compose up -d
docker exec cli bash /work/scripts/up.sh
docker exec cli bash /work/scripts/smoke.sh one
docker stop peer0.pharmacy.careloop.test > /dev/null && echo "== pharmacy peer stopped"
docker exec cli bash /work/scripts/smoke.sh two
docker start peer0.pharmacy.careloop.test > /dev/null && echo "== pharmacy peer restarted"
docker exec cli bash /work/scripts/smoke.sh three
