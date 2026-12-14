# Shared settings for the scripts that run inside the cli container.
set -euo pipefail
CHANNEL=carenetwork
CC=careloop
C=/work/crypto
ORDERER=orderer.careloop.test:7050
OTLS=$C/ordererOrganizations/careloop.test/orderers/orderer.careloop.test/tls
ORDERER_CA=$OTLS/ca.crt
ORGS=(hospital clinic imaging pharmacy)
declare -A MSP=([hospital]=HospitalMSP [clinic]=SpecialistClinicMSP [imaging]=ImagingCentreMSP [pharmacy]=PharmacyMSP)

domain() { echo "$1.careloop.test"; }

# Act as an organisation's admin against that organisation's own peer.
as_org() {
  local d; d=$(domain "$1")
  export CORE_PEER_TLS_ENABLED=true CORE_PEER_LOCALMSPID=${MSP[$1]} CORE_PEER_ADDRESS=peer0.$d:7051
  export CORE_PEER_TLS_ROOTCERT_FILE=$C/peerOrganizations/$d/peers/peer0.$d/tls/ca.crt
  export CORE_PEER_MSPCONFIGPATH=$C/peerOrganizations/$d/users/Admin@$d/msp
}

peer_args() {
  local o d
  for o in "$@"; do
    d=$(domain "$o")
    printf -- '--peerAddresses peer0.%s:7051 --tlsRootCertFiles %s ' "$d" "$C/peerOrganizations/$d/peers/peer0.$d/tls/ca.crt"
  done
}

retry() {
  local i
  for i in 1 2 3 4 5 6 7 8 9 10; do "$@" && return 0; sleep 3; done
  return 1
}
