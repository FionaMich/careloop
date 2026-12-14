# Join the orderer and all four peers to the channel, then install, approve and commit the chaincode.
source /work/scripts/lib.sh

echo "== channel $CHANNEL"
retry osnadmin channel join --channelID "$CHANNEL" --config-block /work/channel.block -o orderer.careloop.test:7053 \
  --ca-file "$ORDERER_CA" --client-cert "$OTLS/server.crt" --client-key "$OTLS/server.key"
for o in "${ORGS[@]}"; do
  as_org "$o"
  retry peer channel join -b /work/channel.block
done

echo "== chaincode"
PKG=/tmp/careloop.tar.gz
peer lifecycle chaincode package "$PKG" --path /work/cc --lang node --label careloop_1.0
for o in "${ORGS[@]}"; do
  as_org "$o"
  peer lifecycle chaincode install "$PKG"
done
ID=$(peer lifecycle chaincode calculatepackageid "$PKG")
# Any two organisations must endorse; the chaincode itself checks which side may make each move.
POLICY="OutOf(2,'HospitalMSP.peer','SpecialistClinicMSP.peer','ImagingCentreMSP.peer','PharmacyMSP.peer')"
COMMON=(-o "$ORDERER" --tls --cafile "$ORDERER_CA" --channelID "$CHANNEL" --name "$CC" --version 1.0 --sequence 1
  --signature-policy "$POLICY" --collections-config /work/cc/collections.json)
for o in "${ORGS[@]}"; do
  as_org "$o"
  peer lifecycle chaincode approveformyorg "${COMMON[@]}" --package-id "$ID"
done
as_org hospital
peer lifecycle chaincode checkcommitreadiness "${COMMON[@]}" --output json
# shellcheck disable=SC2046
peer lifecycle chaincode commit "${COMMON[@]}" $(peer_args hospital clinic imaging)
peer lifecycle chaincode querycommitted --channelID "$CHANNEL" --name "$CC"
